using System.IO.Compression;
using System.Text.Json;
using PSCommonUtils.Enums;

namespace PSCommonUtils.Internal;

internal static class SetupHelper
{
    private static readonly string _managedRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PSCommonUtils"
    );

    // ── Paths ────────────────────────────────────────────────────────────────

    public static string ManagedBinDir => Path.Combine(_managedRoot, "bin");
    public static string TempDir => Path.Combine(_managedRoot, "tmp");
    public static string ConfigPath => Path.Combine(_managedRoot, "config.json");

    public static string FfmpegExe => Path.Combine(ManagedBinDir, "ffmpeg.exe");
    public static string FfprobeExe => Path.Combine(ManagedBinDir, "ffprobe.exe");
    public static string FfplayExe => Path.Combine(ManagedBinDir, "ffplay.exe");
    public static string YtDlpExe => Path.Combine(ManagedBinDir, "yt-dlp.exe");
    public static string AudioSepExe => Path.Combine(ManagedBinDir, "audio-separator.exe");

    public static bool FfmpegInstalled => File.Exists(FfmpegExe);
    public static bool YtDlpInstalled => File.Exists(YtDlpExe);
    public static bool AudioSepInstalled => File.Exists(AudioSepExe);

    public static bool IsUvAvailable()
    {
        try
        {
            ProcessHelper.CaptureOutput("uv", ["--version"]);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ── HTTP ─────────────────────────────────────────────────────────────────

    // Static client — avoids socket exhaustion from repeated instantiation.
    private static readonly HttpClient _http = new()
    {
        DefaultRequestHeaders = { { "User-Agent", "PSCommonUtils/1.0" } },
        Timeout = TimeSpan.FromMinutes(30),
    };

    // Synchronous download so the onProgress callback fires on the caller's thread,
    // which is required for PowerShell's WriteProgress API.
    public static void DownloadFile(string url, string destPath, Action<int> onProgress)
    {
        using var response = _http.Send(
            new HttpRequestMessage(HttpMethod.Get, url),
            HttpCompletionOption.ResponseHeadersRead
        );
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1L;
        var buffer = new byte[81920];
        var downloaded = 0L;
        var lastPct = -1;

        using var src = response.Content.ReadAsStream();
        using var dest = File.Create(destPath);

        int read;
        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
        {
            dest.Write(buffer, 0, read);
            downloaded += read;

            if (total > 0)
            {
                var pct = (int)(downloaded * 100 / total);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    onProgress(pct);
                }
            }
        }
    }

    // ── GitHub release queries ────────────────────────────────────────────────

    public static async Task<(
        string Url,
        string FfmpegVersion,
        string Release
    )> GetNomercyFfmpegLatestAsync()
    {
        var json = await _http.GetStringAsync(
            "https://api.github.com/repos/NoMercy-Entertainment/nomercy-ffmpeg/releases/latest"
        );
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "unknown";

        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (name.Contains("windows") && name.Contains("x86_64") && name.EndsWith(".zip"))
            {
                var url = asset.GetProperty("browser_download_url").GetString()!;
                // "ffmpeg-8.0-windows-x86_64-v1.0.34.zip" → "8.0"
                var parts = name.Split('-');
                var version = parts.Length > 1 ? parts[1] : "unknown";
                return (url, version, tag);
            }
        }

        throw new InvalidOperationException(
            "No windows-x86_64 .zip asset found in the latest NoMercy ffmpeg release."
        );
    }

    public static async Task<string> GetYtDlpLatestVersionAsync()
    {
        var json = await _http.GetStringAsync(
            "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest"
        );
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("tag_name").GetString() ?? "unknown";
    }

    // ── Zip extraction ────────────────────────────────────────────────────────

    // Extracts only the named files from a zip archive, overwriting existing files.
    public static void ExtractFromZip(string zipPath, string destDir, string[] filenames)
    {
        Directory.CreateDirectory(destDir);
        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            if (
                filenames.Any(f => string.Equals(entry.Name, f, StringComparison.OrdinalIgnoreCase))
            )
                entry.ExtractToFile(Path.Combine(destDir, entry.Name), overwrite: true);
        }
    }

    // ── uv / audio-separator ─────────────────────────────────────────────────

    public static string GetPipExtra(AudioSeparatorVariant variant) =>
        variant switch
        {
            AudioSeparatorVariant.Cuda => "gpu",
            AudioSeparatorVariant.DirectML => "dml",
            _ => "cpu",
        };

    // Runs uv tool install/upgrade with UV_TOOL_BIN_DIR pointed at our managed bin
    // so the audio-separator shim lands alongside all other managed binaries.
    // Returns the process exit code. Output streams directly to the console.
    public static (int ExitCode, string Output) RunUvToolInstall(
        AudioSeparatorVariant variant,
        Action<string> onLine
    )
    {
        var extra = GetPipExtra(variant);
        var args = new List<string>
        {
            "tool",
            "install",
            $"audio-separator[{extra}]",
            "--reinstall",
            // Pin to Python 3.11 — audio-separator's ML dependencies (diffq-fixed, torch,
            // onnxruntime) ship pre-built wheels for 3.11 but not for 3.13/3.14 yet.
            "--python",
            "3.11",
        };

        return RunUv([.. args], onLine);
    }

    // After uv tool install, PyPI's torch (CPU-only, higher version number) wins over the
    // PyTorch CUDA index. Fix by force-reinstalling torch directly into the tool's venv.
    public static (int ExitCode, string Output) RunUvCudaTorchFix(Action<string> onLine)
    {
        var toolPython = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "uv",
            "tools",
            "audio-separator",
            "Scripts",
            "python.exe"
        );

        return RunUv(
            [
                "pip",
                "install",
                "--python",
                toolPython,
                "torch",
                "torchvision",
                "torchaudio",
                "--index-url",
                "https://download.pytorch.org/whl/cu121",
            ],
            onLine
        );
    }

    public static (int ExitCode, string Output) RunUvToolUpgrade(Action<string> onLine)
    {
        return RunUv(["tool", "upgrade", "audio-separator"], onLine);
    }

    private static (int ExitCode, string Output) RunUv(string[] args, Action<string> onLine)
    {
        var startInfo = new System.Diagnostics.ProcessStartInfo("uv", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // Route the audio-separator shim into our managed bin so it stays alongside
        // ffmpeg and yt-dlp — even though uv itself is system-installed.
        startInfo.Environment["UV_TOOL_BIN_DIR"] = ManagedBinDir;
        return ProcessHelper.RunStreamingOutput(startInfo, onLine);
    }

    // ── Installed version capture ─────────────────────────────────────────────

    public static string GetInstalledVersion(string exePath, string arg = "--version")
    {
        try
        {
            return ProcessHelper.CaptureOutput(exePath, [arg]).Trim().Split('\n')[0].Trim();
        }
        catch
        {
            return "unknown";
        }
    }

    // ── User PATH management ──────────────────────────────────────────────────

    public static bool IsOnUserPath(string dir)
    {
        var userPath =
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
        return userPath
            .Split(';')
            .Any(p =>
                string.Equals(
                    p.TrimEnd(Path.DirectorySeparatorChar),
                    dir.TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase
                )
            );
    }

    public static void AddToUserPath(string dir)
    {
        if (IsOnUserPath(dir))
            return;
        var current =
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
        var updated = string.IsNullOrEmpty(current) ? dir : $"{current};{dir}";
        Environment.SetEnvironmentVariable("PATH", updated, EnvironmentVariableTarget.User);
    }
}
