using System.Diagnostics;
using System.Runtime.InteropServices;
using PSCommonUtils.Enums;
using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsData.Export, "VideoClip", SupportsShouldProcess = true)]
public class ExportVideoClipCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public string Uri { get; set; }

    // PowerShell natively coerces strings like "0:42" or "1:30:00" to TimeSpan
    [Parameter(Mandatory = true, Position = 1)]
    public TimeSpan StartTime { get; set; }

    [Parameter(Mandatory = true, Position = 2)]
    public TimeSpan EndTime { get; set; }

    [Parameter]
    public string OutputPath { get; set; }

    [Parameter]
    public double MaxSizeMB { get; set; } = 10.0;

    [Parameter]
    public SwitchParameter Preview { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    [Parameter]
    public CookiesFromBrowser CookiesFromBrowser { get; set; } = CookiesFromBrowser.Firefox;

    [Parameter]
    public JsRuntime JsRuntime { get; set; } = JsRuntime.Node;

    [Parameter]
    public FfmpegLogLevel LogLevel { get; set; } = FfmpegLogLevel.Warning;

    [Parameter]
    public string YtdlpPath { get; set; } = "yt-dlp.exe";

    [Parameter]
    public string FfmpegPath { get; set; } = "ffmpeg.exe";

    [Parameter]
    public string FfplayPath { get; set; } = "ffplay.exe";

    protected override void ProcessRecord()
    {
        WriteVerbose($"[Export-VideoClip] Resolving streams for: {Uri}");

        var streams = YtdlpService.ResolveStreams(
            Uri,
            YtdlpPath,
            CookiesFromBrowser,
            JsRuntime,
            out var ytdlpError
        );
        if (streams == null)
        {
            WriteWarning($"[Export-VideoClip] Failed to resolve streams for: {Uri}");
            if (!string.IsNullOrWhiteSpace(ytdlpError))
                WriteWarning(ytdlpError.Trim());
            return;
        }

        var duration = (EndTime - StartTime).TotalSeconds;
        var startSec = StartTime.TotalSeconds.ToString("F3");
        var durationSec = duration.ToString("F3");

        WriteVerbose($"[Export-VideoClip] Clip: {startSec}s for {durationSec}s");

        if (Preview)
        {
            RunPreview(streams, startSec, durationSec);
            return;
        }

        RunEncode(streams, startSec, durationSec, duration);
    }

    private void RunPreview(YtdlpStreamResult streams, string startSec, string durationSec)
    {
        // ffplay can't take two inputs, so pipe ffmpeg (which muxes video+audio) into ffplay stdin
        string[] ffmpegArgs =
        [
            "-hide_banner",
            "-loglevel",
            LogLevel.ToString().ToLowerInvariant(),
            "-ss",
            startSec,
            "-t",
            durationSec,
            "-i",
            streams.VideoUrl,
            "-ss",
            startSec,
            "-t",
            durationSec,
            "-i",
            streams.AudioUrl,
            "-map",
            "0:v",
            "-map",
            "1:a",
            "-f",
            "matroska",
            "pipe:1",
        ];

        string[] ffplayArgs = ["-hide_banner", "-"];

        WriteVerbose($"[Export-VideoClip] Launching ffplay preview (ffmpeg -> ffplay pipe)");

        var ffmpegInfo = new ProcessStartInfo(FfmpegPath, ffmpegArgs)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };

        var ffplayInfo = new ProcessStartInfo(FfplayPath, ffplayArgs)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
        };

        using var ffmpeg =
            Process.Start(ffmpegInfo)
            ?? throw new InvalidOperationException("Failed to start ffmpeg");
        using var ffplay =
            Process.Start(ffplayInfo)
            ?? throw new InvalidOperationException("Failed to start ffplay");

        var pipeTask = ffmpeg.StandardOutput.BaseStream.CopyToAsync(
            ffplay.StandardInput.BaseStream
        );
        ffmpeg.WaitForExit();
        ffplay.StandardInput.Close();
        pipeTask.GetAwaiter().GetResult();
        ffplay.WaitForExit();
    }

    private void RunEncode(
        YtdlpStreamResult streams,
        string startSec,
        string durationSec,
        double durationSeconds
    )
    {
        // Resolve output path
        var outputPath = OutputPath;
        if (string.IsNullOrEmpty(outputPath))
        {
            var title = streams.Metadata?.Title ?? "clip";
            var safeName = SanitizeFileName(title);
            outputPath = Path.Combine(
                SessionState.Path.CurrentFileSystemLocation.Path,
                $"{safeName}.webm"
            );
        }

        if (File.Exists(outputPath) && !Force)
        {
            WriteWarning(
                $"[Export-VideoClip] File already exists (use -Force to overwrite): {outputPath}"
            );
            return;
        }

        // Build preset, overriding MaxSizeMB if the user supplied it
        var preset = VideoClipPreset.Discord10MB with
        {
            MaxSizeMB = MaxSizeMB,
        };

        var videoBitrateKbps = preset.CalculateVideoBitrateKbps(durationSeconds);
        WriteVerbose(
            $"[Export-VideoClip] Video bitrate: {videoBitrateKbps}k (duration: {durationSeconds:F1}s, max: {preset.MaxSizeMB}MB)"
        );

        // Two-pass log file base (ffmpeg appends -0.log)
        var passLogBase = Path.Combine(Path.GetTempPath(), $"ffmpeg2pass-{Guid.NewGuid():N}");

        var logLevel = LogLevel.ToString().ToLowerInvariant();

        // scale filter: shrink to fit within MaxWidth x MaxHeight, keep aspect ratio,
        // ensure dimensions are divisible by 2 (VP9 requirement)
        var scaleFilter =
            $"scale='min({preset.MaxWidth},iw)':'min({preset.MaxHeight},ih)'"
            + ":force_original_aspect_ratio=decrease:force_divisible_by=2";

        // Null output device — NUL on Windows, /dev/null elsewhere
        var nullOutput = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "NUL" : "/dev/null";

        try
        {
            RunPass1(
                streams.VideoUrl,
                startSec,
                durationSec,
                videoBitrateKbps,
                logLevel,
                scaleFilter,
                passLogBase,
                nullOutput,
                outputPath
            );

            RunPass2(
                streams.VideoUrl,
                streams.AudioUrl,
                startSec,
                durationSec,
                videoBitrateKbps,
                logLevel,
                scaleFilter,
                passLogBase,
                outputPath,
                preset
            );
        }
        finally
        {
            CleanupPassLog(passLogBase);
        }

        if (File.Exists(outputPath))
        {
            Host.UI.WriteLine(
                ConsoleColor.Green,
                Host.UI.RawUI.BackgroundColor,
                $"[Export-VideoClip] Exported: {outputPath}"
            );
        }
    }

    private void RunPass1(
        string videoUrl,
        string startSec,
        string durationSec,
        int videoBitrateKbps,
        string logLevel,
        string scaleFilter,
        string passLogBase,
        string nullOutput,
        string outputPath
    )
    {
        // -ss before -i resets the timeline; use -t (duration) not -to for consistency
        string[] args =
        [
            "-hide_banner",
            "-loglevel",
            logLevel,
            "-stats",
            "-ss",
            startSec,
            "-t",
            durationSec,
            "-i",
            videoUrl,
            "-map",
            "0:v",
            "-c:v",
            "libvpx-vp9",
            "-b:v",
            $"{videoBitrateKbps}k",
            "-deadline",
            "good",
            "-cpu-used",
            "4",
            "-vf",
            scaleFilter,
            "-pass",
            "1",
            "-passlogfile",
            passLogBase,
            "-an",
            "-f",
            "null",
            nullOutput,
        ];

        if (!ShouldProcess(outputPath, "Export video clip (pass 1)"))
            return;

        WriteVerbose($"[Export-VideoClip] Running pass 1");
        ProcessHelper.RunInteractive(FfmpegPath, args);
    }

    private void RunPass2(
        string videoUrl,
        string audioUrl,
        string startSec,
        string durationSec,
        int videoBitrateKbps,
        string logLevel,
        string scaleFilter,
        string passLogBase,
        string outputPath,
        VideoClipPreset preset
    )
    {
        // Two inputs: video stream and audio stream (separate CDN URLs from yt-dlp bestvideo+bestaudio)
        // -ss before each -i resets the timeline; use -t for duration
        string[] args =
        [
            "-hide_banner",
            "-loglevel",
            logLevel,
            "-stats",
            "-ss",
            startSec,
            "-t",
            durationSec,
            "-i",
            videoUrl,
            "-ss",
            startSec,
            "-t",
            durationSec,
            "-i",
            audioUrl,
            "-map",
            "0:v",
            "-map",
            "1:a",
            "-c:v",
            "libvpx-vp9",
            "-b:v",
            $"{videoBitrateKbps}k",
            "-deadline",
            "good",
            "-cpu-used",
            "4",
            "-vf",
            scaleFilter,
            "-pass",
            "2",
            "-passlogfile",
            passLogBase,
            "-c:a",
            preset.AudioCodec,
            "-b:a",
            $"{preset.AudioBitrateKbps}k",
            "-y",
            outputPath,
        ];

        if (!ShouldProcess(outputPath, "Export video clip (pass 2)"))
            return;

        WriteVerbose($"[Export-VideoClip] Running pass 2");
        ProcessHelper.RunInteractive(FfmpegPath, args);
    }

    private static void CleanupPassLog(string passLogBase)
    {
        // ffmpeg creates <passlogfile>-0.log
        var logFile = $"{passLogBase}-0.log";
        try
        {
            if (File.Exists(logFile))
                File.Delete(logFile);
        }
        catch
        {
            // Cleanup failure is non-fatal
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Where(c => !invalid.Contains(c)).ToArray());
    }
}
