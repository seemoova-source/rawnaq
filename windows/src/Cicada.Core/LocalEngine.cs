using System.Diagnostics;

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

    readonly List<Process> started = [];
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
        }
    }

    public void Dispose() => Stop();
}
