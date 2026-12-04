using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace Cicada;

/// <summary>
/// The models on this PC: whisper.cpp hears, llama.cpp answers, both on loopback only.
/// Nothing here talks to the internet. The files live under %APPDATA%\Rawnaq\models and the
/// executables under %APPDATA%\Rawnaq\runtimes; when they are missing <see cref="Present"/> is false
/// and the app keeps using whatever service the user configured.
/// </summary>
public sealed class LocalEngine : IDisposable
{
    public const string TextModel = "Qwen2.5-7B-Instruct-Q4_K_M.gguf";
    public const string HearModel = "ggml-large-v3-turbo.bin";
    public const string TextAlias = "rawnaq-local";
    public const int TextPort = 8080;
    public const int HearPort = 8081;

    public static string ModelsDir => Path.Combine(Paths.Root, "models");
    public static string RuntimesDir => Path.Combine(Paths.Root, "runtimes");
    public static string TextBase => $"http://127.0.0.1:{TextPort}/v1/";
    public static string HearBase => $"http://127.0.0.1:{HearPort}/v1/";
    public static string TextExe => Path.Combine(RuntimesDir, "llama", "llama-server.exe");
    public static string HearExe => Path.Combine(RuntimesDir, "whisper", "whisper-server.exe");

    public static bool Present =>
        File.Exists(Path.Combine(ModelsDir, TextModel)) && File.Exists(TextExe);

    /// <summary>The engine the app is using, set once at startup; the translator asks it to hear.</summary>
    public static LocalEngine? Current { get; set; }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    readonly List<Process> started = [];
    Process? hearer;
    readonly object gate = new();

    public bool Running { get { lock (gate) return started.Any(p => !p.HasExited); } }

    /// <summary>Starts llama-server for text. Hearing needs whisper-server and the audio shim, added later.</summary>
    public bool StartText()
    {
        lock (gate)
        {
            if (started.Any(p => !p.HasExited)) return true;
            if (!Present) { Log.Debug("local: models or runtimes are missing"); return false; }
            try
            {
                var info = new ProcessStartInfo(TextExe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(TextExe)!,
                };
                foreach (var a in new[] { "-m", Path.Combine(ModelsDir, TextModel), "--host", "127.0.0.1",
                                          "--port", TextPort.ToString(), "-c", "4096", "-t", "4",
                                          "--alias", TextAlias })
                    info.ArgumentList.Add(a);
                var p = Process.Start(info);
                if (p is null) return false;
                p.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 }) Log.Debug($"local: {e.Data}"); };
                p.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 }) Log.Debug($"local: {e.Data}"); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                started.Add(p);
                Log.Debug($"local: llama-server on {TextBase}");
                return true;
            }
            catch (Exception e) { Log.Debug($"local: start failed {e.GetType().Name}"); return false; }
        }
    }

    /// <summary>
    /// Waits until llama-server has the model in memory and answers. A 4.7 GB model takes half a
    /// minute to load, and until it does the port answers 503: the app must not send its first
    /// request into that.
    /// </summary>
    public async Task<bool> TextReady(TimeSpan within, CancellationToken cancel = default)
    {
        var until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until)
        {
            try
            {
                using var res = await Http.GetAsync($"http://127.0.0.1:{TextPort}/v1/models", cancel);
                if (res.IsSuccessStatusCode) return true;
            }
            catch (OperationCanceledException) { return false; }
            catch { }
            try { await Task.Delay(1500, cancel); } catch { return false; }
        }
        return false;
    }

    /// <summary>Waits until whisper-server is listening, so the first chunk is not posted to a server still loading its model.</summary>
    public async Task<bool> HearReady(TimeSpan within, CancellationToken cancel = default)
    {
        var until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until)
        {
            try
            {
                using var res = await Http.GetAsync($"http://127.0.0.1:{HearPort}/health", cancel);
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch { }
            try { await Task.Delay(1000, cancel); } catch { return false; }
        }
        return false;
    }

    public bool HearRunning { get { lock (gate) return hearer is { HasExited: false }; } }

    /// <summary>Starts whisper-server, on demand: only when a chunk actually needs hearing.</summary>
    public bool StartHear()
    {
        lock (gate)
        {
            if (hearer is { HasExited: false }) return true;
            var model = Path.Combine(ModelsDir, HearModel);
            if (!File.Exists(model) || !File.Exists(HearExe)) { Log.Debug("local: whisper model or runtime missing"); return false; }
            try
            {
                var info = new ProcessStartInfo(HearExe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(HearExe)!,
                };
                foreach (var a in new[] { "-m", model, "--host", "127.0.0.1", "--port", HearPort.ToString(), "-t", "4" })
                    info.ArgumentList.Add(a);
                var p = Process.Start(info);
                if (p is null) return false;
                p.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 }) Log.Debug($"local: {e.Data}"); };
                p.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 }) Log.Debug($"local: {e.Data}"); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                hearer = p;
                Log.Debug($"local: whisper-server on {HearBase}");
                return true;
            }
            catch (Exception e) { Log.Debug($"local: whisper start failed {e.GetType().Name}"); return false; }
        }
    }

    /// <summary>One chunk of audio in, its transcript out. Null when the engine cannot answer.</summary>
    public async Task<string?> Transcribe(byte[] wav, string? language, CancellationToken cancel = default)
    {
        if (!HearRunning && !StartHear()) return null;
        if (!await HearReady(TimeSpan.FromSeconds(150), cancel)) { Log.Debug("local: whisper never became ready"); return null; }
        try
        {
            using var form = new MultipartFormDataContent();
            var audio = new ByteArrayContent(wav);
            audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(audio, "file", "audio.wav");
            form.Add(new StringContent("json"), "response_format");
            form.Add(new StringContent("0"), "temperature");
            form.Add(new StringContent(!string.IsNullOrWhiteSpace(language) && language is not ("auto" or "system") ? language : "auto"), "language");
            using var res = await Http.PostAsync($"http://127.0.0.1:{HearPort}/inference", form, cancel);
            var body = await res.Content.ReadAsStringAsync(cancel);
            if (!res.IsSuccessStatusCode) { Log.Debug($"local: whisper answered {(int)res.StatusCode}"); return null; }
            var text = JsonNode.Parse(body)?["text"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (Exception e) { Log.Debug($"local: transcribe failed {e.GetType().Name}"); return null; }
    }

    public void Stop()
    {
        lock (gate)
        {
            foreach (var p in started)
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
                p.Dispose();
            }
            started.Clear();
            if (hearer is { } h)
            {
                try { if (!h.HasExited) h.Kill(entireProcessTree: true); } catch { }
                h.Dispose();
                hearer = null;
            }
        }
    }

    public void Dispose() => Stop();
}
