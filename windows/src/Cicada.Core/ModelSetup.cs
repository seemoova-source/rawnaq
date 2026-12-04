using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Cicada;

/// <summary>
/// The model files that ship with the app. They come from the public release once, are checked
/// against their sha256, joined into the one file llama.cpp reads, and unpacked into
/// %APPDATA%\Rawnaq. No key, no account, no payment: that is the whole point of shipping them.
/// </summary>
public static class ModelSetup
{
    public const string ReleaseBase = "https://github.com/seemoova-source/rawnaq/releases/download/models-1.0.0/";

    /// <summary>One file to fetch, with the size and hash it must have.</summary>
    public sealed record Piece(string Name, long Size, string Sha256)
    {
        public string Url => ReleaseBase + Name;
    }

    /// <summary>What the progress screen shows: the file being fetched and the bytes done of the bytes total.</summary>
    public sealed record Step(string What, long Done, long Total)
    {
        public double Fraction => Total <= 0 ? 0 : Math.Clamp((double)Done / Total, 0, 1);
    }

    public static readonly Piece[] TextParts =
    [
        new("qwen2.5-7b-instruct-q4_k_m.gguf.00.part", 1_900_000_000, "806ca60950a4f9a66ba6952125e92cb3dc30e7ec6a454115b77c41fa47336ca5"),
        new("qwen2.5-7b-instruct-q4_k_m.gguf.01.part", 1_900_000_000, "764f03f7af2b13f9291888eb7f163784bd3cac0654068cf8d5c666c2d5b936db"),
        new("qwen2.5-7b-instruct-q4_k_m.gguf.02.part", 883_074_240, "8b15c75ae9fb0c245485bc6c853b9e6916b459ca8e19d792ab4d02a761da037e"),
    ];

    public static readonly Piece TextWhole = new(LocalEngine.TextModel, 4_683_074_240, "65b8fcd92af6b4fefa935c625d1ac27ea29dcb6ee14589c55a8f115ceaaa1423");
    public static readonly Piece HearModel = new(LocalEngine.HearModel, 1_624_555_275, "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69");
    public static readonly Piece LlamaRuntime = new("llama-runtime-windows.zip", 25_598_869, "d9b2812c0f8e92608e7658ad890aab0025e7265457950c8d04452b3610c9b044");
    public static readonly Piece WhisperRuntime = new("whisper-runtime-windows.zip", 9_168_428, "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b");

    public static Piece[] Pieces => [.. TextParts, HearModel, LlamaRuntime, WhisperRuntime];

    /// <summary>Everything the engine needs is already on disk and the right size.</summary>
    public static bool Ready =>
        File.Exists(Path.Combine(LocalEngine.ModelsDir, LocalEngine.TextModel)) &&
        File.Exists(Path.Combine(LocalEngine.ModelsDir, LocalEngine.HearModel)) &&
        File.Exists(LocalEngine.TextExe) &&
        File.Exists(LocalEngine.HearExe);

    public static string DownloadsDir => Path.Combine(Paths.Root, "downloads");

    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Fetches, checks, joins and unpacks whatever is missing. Returns false with the reason in the
    /// log when something cannot be had; a half-finished download is kept so the next run resumes.
    /// </summary>
    public static async Task<bool> EnsureAsync(IProgress<Step>? progress = null, CancellationToken cancel = default)
    {
        try
        {
            Directory.CreateDirectory(LocalEngine.ModelsDir);
            Directory.CreateDirectory(LocalEngine.RuntimesDir);
            Directory.CreateDirectory(DownloadsDir);
        }
        catch (Exception e) { Log.Debug($"models: cannot make the folders ({e.GetType().Name})"); return false; }

        ImportBeside();
        var total = Pieces.Sum(p => p.Size);
        long done = 0;
        foreach (var piece in Pieces)
        {
            if (!await HaveAsync(piece, progress, done, total, cancel)) return false;
            done += piece.Size;
        }

        var text = Path.Combine(LocalEngine.ModelsDir, TextWhole.Name);
        if (!File.Exists(text) || Sha256(text) != TextWhole.Sha256)
        {
            progress?.Report(new("تجميع الموديل", done, total));
            if (!Join([.. TextParts.Select(p => Path.Combine(DownloadsDir, p.Name))], text, TextWhole.Sha256)) return false;
        }
        foreach (var part in TextParts) TryDelete(Path.Combine(DownloadsDir, part.Name));

        if (!Move(Path.Combine(DownloadsDir, HearModel.Name), Path.Combine(LocalEngine.ModelsDir, HearModel.Name))) return false;
        if (!Unpack(LlamaRuntime, Path.Combine(LocalEngine.RuntimesDir, "llama"), null)) return false;
        // whisper.cpp's Windows build keeps its exes under Release/; the engine starts them from the folder itself.
        if (!Unpack(WhisperRuntime, Path.Combine(LocalEngine.RuntimesDir, "whisper"), "Release")) return false;

        progress?.Report(new("تم", total, total));
        return Ready;
    }

    /// <summary>The last reason a fetch failed, in plain Arabic, for the screen to show.</summary>
    public static string? LastError { get; private set; }

    /// <summary>Folders where a person can drop the downloaded files by hand: next to the app, in models\ or downloads\.</summary>
    public static string[] BesideFolders
    {
        get
        {
            var exe = AppContext.BaseDirectory;
            return [exe, Path.Combine(exe, "models"), Path.Combine(exe, "downloads")];
        }
    }

    /// <summary>Files placed by hand next to the app are copied in, if their size matches, so a slow or blocked connection is not the end.</summary>
    static void ImportBeside()
    {
        foreach (var piece in Pieces)
        {
            var target = Path.Combine(DownloadsDir, piece.Name);
            if (File.Exists(target) && new FileInfo(target).Length == piece.Size) continue;
            foreach (var folder in BesideFolders)
            {
                var from = Path.Combine(folder, piece.Name);
                try
                {
                    if (File.Exists(from) && new FileInfo(from).Length == piece.Size)
                    {
                        Log.Debug($"models: found {piece.Name} in {folder}");
                        File.Copy(from, target, overwrite: true);
                        break;
                    }
                }
                catch (Exception e) { Log.Debug($"models: copying {piece.Name} failed ({e.GetType().Name})"); }
            }
        }
    }

    static async Task<bool> HaveAsync(Piece piece, IProgress<Step>? progress, long done, long total, CancellationToken cancel)
    {
        var file = Path.Combine(DownloadsDir, piece.Name);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var have = File.Exists(file) ? new FileInfo(file).Length : 0;
            if (have > piece.Size) { TryDelete(file); have = 0; }
            if (have == piece.Size)
            {
                if (Sha256(file) == piece.Sha256) return true;
                Log.Debug($"models: {piece.Name} is the wrong file, fetched again");
                TryDelete(file);
                have = 0;
            }
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, piece.Url);
                if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
                if (have > 0 && response.StatusCode != HttpStatusCode.PartialContent) { TryDelete(file); continue; }
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancel);
                await using var target = new FileStream(file, have > 0 ? FileMode.Append : FileMode.Create,
                    FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                var buffer = new byte[1 << 16];
                long at = have;
                int read;
                while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                    at += read;
                    progress?.Report(new(piece.Name, done + at, total));
                }
                await target.FlushAsync(cancel);
            }
            catch (OperationCanceledException) { Log.Debug("models: stopped"); return false; }
            catch (Exception e) { LastError = $"{e.GetType().Name}: {e.Message}"; Log.Debug($"models: {piece.Name} failed ({e.GetType().Name})"); return false; }
        }
        return File.Exists(file) && new FileInfo(file).Length == piece.Size && Sha256(file) == piece.Sha256;
    }

    /// <summary>Joins the parts into the one file llama.cpp opens, and refuses a result that does not match.</summary>
    public static bool Join(string[] parts, string target, string expected)
    {
        var temp = target + ".joining";
        try
        {
            foreach (var part in parts)
                if (!File.Exists(part)) { Log.Debug($"models: {Path.GetFileName(part)} is missing"); return false; }
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                foreach (var part in parts)
                    using (var input = File.OpenRead(part)) input.CopyTo(output, 1 << 20);
            var actual = Sha256(temp);
            if (actual != expected)
            {
                Log.Debug($"models: the joined file does not match ({actual[..12]}…)");
                TryDelete(temp);
                return false;
            }
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception e)
        {
            Log.Debug($"models: join failed ({e.GetType().Name})");
            TryDelete(temp);
            return false;
        }
    }

    static bool Unpack(Piece piece, string folder, string? flatten)
    {
        var zip = Path.Combine(DownloadsDir, piece.Name);
        try
        {
            if (!File.Exists(zip)) { Log.Debug($"models: {piece.Name} is missing"); return false; }
            Directory.CreateDirectory(folder);
            ZipFile.ExtractToDirectory(zip, folder, overwriteFiles: true);
            if (flatten is { } inner && Directory.Exists(Path.Combine(folder, inner)))
            {
                var from = Path.Combine(folder, inner);
                foreach (var file in Directory.GetFiles(from))
                    File.Move(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
                Directory.Delete(from, recursive: true);
            }
            TryDelete(zip);
            return true;
        }
        catch (Exception e) { Log.Debug($"models: unpacking {piece.Name} failed ({e.GetType().Name})"); return false; }
    }

    static bool Move(string from, string to)
    {
        try
        {
            if (!File.Exists(from)) { Log.Debug($"models: {Path.GetFileName(from)} is missing"); return false; }
            if (File.Exists(to) && new FileInfo(to).Length == new FileInfo(from).Length) { TryDelete(from); return true; }
            File.Move(from, to, overwrite: true);
            return true;
        }
        catch (Exception e) { Log.Debug($"models: moving {Path.GetFileName(from)} failed ({e.GetType().Name})"); return false; }
    }

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
