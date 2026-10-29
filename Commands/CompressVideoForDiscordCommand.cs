using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using PSCommonUtils.Enums;
using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(
    VerbsData.Compress,
    "VideoForDiscord",
    DefaultParameterSetName = "Path",
    SupportsShouldProcess = true
)]
public partial class CompressVideoForDiscordCommand : PSCmdlet
{
    private static readonly string[] _progressFieldPrefixes =
    [
        "frame=",
        "fps=",
        "stream_",
        "bitrate=",
        "total_size=",
        "out_time",
        "dup_frames=",
        "drop_frames=",
        "speed=",
        "progress=",
    ];

    [GeneratedRegex(@"^out_time=(?<Hours>\d+):(?<Minutes>\d+):(?<Seconds>\d+)\.(?<Fraction>\d+)$")]
    private static partial Regex OutTimePattern { get; }

    [Parameter(
        ParameterSetName = "Path",
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true
    )]
    [SupportsWildcards]
    public string[] Path { get; set; }

    [Parameter(
        ParameterSetName = "LiteralPath",
        Mandatory = true,
        ValueFromPipelineByPropertyName = true
    )]
    [Alias("PSPath", "LP")]
    public string[] LiteralPath { get; set; }

    [Parameter]
    public string OutputPath { get; set; }

    [Parameter]
    public double MaxSizeMB { get; set; } = 9.5;

    [Parameter]
    public double TargetBitsPerPixel { get; set; } = 0.05;

    [Parameter]
    public int? AudioBitrateKbps { get; set; }

    [Parameter]
    public int? MaxWidth { get; set; }

    [Parameter]
    public int? MaxHeight { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    [Parameter]
    public FfmpegLogLevel LogLevel { get; set; } = FfmpegLogLevel.Warning;

    [Parameter]
    public string FfmpegPath { get; set; } = "ffmpeg.exe";

    [Parameter]
    public string FfprobePath { get; set; } = "ffprobe.exe";

    protected override void ProcessRecord()
    {
        var paths = (ParameterSetName == "LiteralPath" ? LiteralPath : Path).SelectMany(p =>
            SessionState.Path.GetResolvedProviderPathFromPSPath(p, out _)
        );

        foreach (var filePath in paths)
            CompressOne(filePath);
    }

    private void CompressOne(string filePath)
    {
        WriteVerbose($"[Compress-VideoForDiscord] Probing: {filePath}");

        string[] probeArgs =
        [
            "-loglevel",
            "fatal",
            "-print_format",
            "json",
            "-show_error",
            "-show_format",
            "-show_streams",
            filePath,
        ];

        var info = VideoInfo.FromJson(ProcessHelper.CaptureOutput(FfprobePath, probeArgs));

        if (info.VideoWidth <= 0 || info.VideoHeight <= 0)
        {
            WriteWarning(
                $"[Compress-VideoForDiscord] No video stream found, skipping: {filePath}"
            );
            return;
        }

        var outputPath = OutputPath;
        if (string.IsNullOrEmpty(outputPath))
        {
            var directory =
                System.IO.Path.GetDirectoryName(filePath)
                ?? SessionState.Path.CurrentFileSystemLocation.Path;
            var baseName = System.IO.Path.GetFileNameWithoutExtension(filePath);
            var candidate = System.IO.Path.Combine(directory, $"{baseName}.webm");

            // Re-running on an already-.webm file would otherwise default to the same path as
            // the input, which ffmpeg correctly refuses (reading and writing one file at once).
            outputPath = IsSameFile(candidate, filePath)
                ? System.IO.Path.Combine(directory, $"{baseName} (compressed).webm")
                : candidate;
        }
        else if (IsSameFile(outputPath, filePath))
        {
            WriteWarning(
                $"[Compress-VideoForDiscord] -OutputPath is the same file as the input, skipping: {filePath}"
            );
            return;
        }

        if (File.Exists(outputPath) && !Force)
        {
            WriteWarning(
                $"[Compress-VideoForDiscord] Output already exists (use -Force to overwrite): {outputPath}"
            );
            return;
        }

        var duration = (double)info.DurationSeconds;
        if (duration <= 0)
        {
            WriteWarning(
                $"[Compress-VideoForDiscord] Could not determine duration, skipping: {filePath}"
            );
            return;
        }

        var hasAudio = !string.IsNullOrEmpty(info.AudioCodec);
        var totalKbps = MaxSizeMB * 8 * 1024 / duration;
        var audioKbps = AudioBitrateKbps ?? ResolveAudioBitrateKbps(totalKbps, hasAudio);

        var preset = VideoClipPreset.Discord10MB with
        {
            MaxSizeMB = MaxSizeMB,
            AudioBitrateKbps = audioKbps,
        };
        var videoKbps = preset.CalculateVideoBitrateKbps(duration);

        if (videoKbps < 150)
        {
            WriteWarning(
                $"[Compress-VideoForDiscord] Only {videoKbps}k available for video over {duration:F1}s at {MaxSizeMB:F1} MB — quality will suffer. Consider trimming the clip."
            );
        }

        var fps = ParseFrameRate(info.VideoFrameRate);
        var (maxWidth, maxHeight) =
            MaxWidth is { } w && MaxHeight is { } h
                ? (w, h)
                : PickResolutionCap(info.VideoWidth, info.VideoHeight, videoKbps, TargetBitsPerPixel, fps);

        WriteVerbose(
            $"[Compress-VideoForDiscord] Budget: {videoKbps}k video + {audioKbps}k audio over {duration:F1}s, capped at {maxWidth}x{maxHeight}"
        );

        var scaleFilter =
            $"scale='min({maxWidth},iw)':'min({maxHeight},ih)'"
            + ":force_original_aspect_ratio=decrease:force_divisible_by=2";

        var logLevel = LogLevel.ToString().ToLowerInvariant();
        var passLogBase = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"ffmpeg2pass-{Guid.NewGuid():N}"
        );

        try
        {
            if (
                !RunPass1(filePath, outputPath, videoKbps, logLevel, scaleFilter, preset, passLogBase, duration)
            )
                return;

            if (
                !RunPass2(
                    filePath,
                    outputPath,
                    videoKbps,
                    audioKbps,
                    hasAudio,
                    logLevel,
                    scaleFilter,
                    preset,
                    passLogBase,
                    duration
                )
            )
                return;

            var targetBytes = (long)(MaxSizeMB * 1024 * 1024);
            var actualBytes = new FileInfo(outputPath).Length;

            if (actualBytes > targetBytes)
            {
                var retryKbps = Math.Max(
                    80,
                    (int)(videoKbps * (targetBytes / (double)actualBytes) * 0.95)
                );
                WriteWarning(
                    $"[Compress-VideoForDiscord] {actualBytes / 1024.0 / 1024.0:F2} MB exceeded the {MaxSizeMB:F1} MB target; retrying at {retryKbps}k video bitrate."
                );

                if (
                    !RunPass2(
                        filePath,
                        outputPath,
                        retryKbps,
                        audioKbps,
                        hasAudio,
                        logLevel,
                        scaleFilter,
                        preset,
                        passLogBase,
                        duration
                    )
                )
                    return;

                actualBytes = new FileInfo(outputPath).Length;
                if (actualBytes > targetBytes)
                {
                    WriteWarning(
                        $"[Compress-VideoForDiscord] Still {actualBytes / 1024.0 / 1024.0:F2} MB after retry — the clip may be too long or busy for this budget. Try a lower -TargetBitsPerPixel or trim it first."
                    );
                }
            }

            WriteProgress(
                new ProgressRecord(1, $"Compress for Discord: {System.IO.Path.GetFileName(filePath)}", "Done")
                {
                    RecordType = ProgressRecordType.Completed,
                }
            );

            Host.UI.WriteLine(
                ConsoleColor.Green,
                Host.UI.RawUI.BackgroundColor,
                $"[Compress-VideoForDiscord] {info.FileSizeMB:F1} MB -> {actualBytes / 1024.0 / 1024.0:F2} MB: {outputPath}"
            );
        }
        finally
        {
            CleanupPassLog(passLogBase);
        }
    }

    private bool RunPass1(
        string inputPath,
        string outputPath,
        int videoKbps,
        string logLevel,
        string scaleFilter,
        VideoClipPreset preset,
        string passLogBase,
        double durationSeconds
    )
    {
        string[] args =
        [
            "-hide_banner",
            "-loglevel",
            logLevel,
            "-progress",
            "pipe:1",
            "-i",
            inputPath,
            "-c:v",
            preset.VideoCodec,
            "-b:v",
            $"{videoKbps}k",
            "-deadline",
            preset.Deadline,
            "-cpu-used",
            preset.CpuUsed.ToString(),
            "-row-mt",
            "1",
            "-vf",
            scaleFilter,
            "-pass",
            "1",
            "-passlogfile",
            passLogBase,
            "-an",
            "-sn",
            "-dn",
            "-f",
            "null",
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "NUL" : "/dev/null",
        ];

        if (!ShouldProcess(outputPath, "Compress video for Discord (pass 1)"))
            return false;

        WriteVerbose("[Compress-VideoForDiscord] Running pass 1");
        List<string> diagnosticLines = [];
        var (exitCode, _) = ProcessHelper.RunStreamingOutput(
            FfmpegPath,
            args,
            CreateProgressReporter(inputPath, passNumber: 1, durationSeconds, diagnosticLines)
        );
        if (exitCode != 0)
            throw new InvalidOperationException(
                $"ffmpeg pass 1 failed with exit code {exitCode}.{FormatDiagnostics(diagnosticLines)}"
            );

        return true;
    }

    private bool RunPass2(
        string inputPath,
        string outputPath,
        int videoKbps,
        int audioKbps,
        bool hasAudio,
        string logLevel,
        string scaleFilter,
        VideoClipPreset preset,
        string passLogBase,
        double durationSeconds
    )
    {
        List<string> args =
        [
            "-hide_banner",
            "-loglevel",
            logLevel,
            "-progress",
            "pipe:1",
            "-i",
            inputPath,
            "-c:v",
            preset.VideoCodec,
            "-b:v",
            $"{videoKbps}k",
            "-deadline",
            preset.Deadline,
            "-cpu-used",
            preset.CpuUsed.ToString(),
            "-row-mt",
            "1",
            "-vf",
            scaleFilter,
            "-pass",
            "2",
            "-passlogfile",
            passLogBase,
            // An .mkv's subtitle track can't be carried into webm (PGS has no webm equivalent),
            // and ffmpeg fails the whole encode trying.
            "-sn",
            "-dn",
        ];

        args.AddRange(hasAudio ? ["-c:a", preset.AudioCodec, "-b:a", $"{audioKbps}k"] : ["-an"]);
        args.AddRange(["-y", outputPath]);

        if (!ShouldProcess(outputPath, "Compress video for Discord (pass 2)"))
            return false;

        WriteVerbose("[Compress-VideoForDiscord] Running pass 2");
        List<string> diagnosticLines = [];
        var (exitCode, _) = ProcessHelper.RunStreamingOutput(
            FfmpegPath,
            args,
            CreateProgressReporter(inputPath, passNumber: 2, durationSeconds, diagnosticLines)
        );
        if (exitCode != 0)
            throw new InvalidOperationException(
                $"ffmpeg pass 2 failed with exit code {exitCode}.{FormatDiagnostics(diagnosticLines)}"
            );

        return true;
    }

    // ffmpeg's "-progress pipe:1" writes each field (out_time=, fps=, bitrate=, speed=, ...) as its
    // own line, ending each tick with "progress=continue"/"progress=end" — so one update's worth of
    // detail arrives as several lines, accumulated here and emitted together on that sentinel.
    private Action<string> CreateProgressReporter(
        string inputPath,
        int passNumber,
        double durationSeconds,
        List<string> diagnosticLines
    )
    {
        double? seconds = null;
        string fps = string.Empty;
        string bitrate = string.Empty;
        string speed = string.Empty;

        return line =>
        {
            if (TryParseOutTime(line, out var parsedSeconds))
            {
                seconds = parsedSeconds;
                return;
            }

            if (TryParseField(line, "fps=", out var parsedFps))
            {
                fps = parsedFps;
                return;
            }

            if (TryParseField(line, "bitrate=", out var parsedBitrate))
            {
                bitrate = parsedBitrate;
                return;
            }

            if (TryParseField(line, "speed=", out var parsedSpeed))
            {
                speed = parsedSpeed;
                return;
            }

            if (line is "progress=continue" or "progress=end")
            {
                if (seconds is { } knownSeconds)
                    EmitProgress(inputPath, passNumber, durationSeconds, knownSeconds, fps, bitrate, speed);
                return;
            }

            if (string.IsNullOrWhiteSpace(line) || IsProgressField(line))
                return;

            diagnosticLines.Add(line);
            WriteVerbose(line);
        };
    }

    private void EmitProgress(
        string inputPath,
        int passNumber,
        double durationSeconds,
        double seconds,
        string fps,
        string bitrate,
        string speed
    )
    {
        var passPercent = durationSeconds > 0 ? Math.Clamp(seconds / durationSeconds * 100, 0, 100) : 100;
        var overallPercent = (int)((passNumber - 1) * 50 + passPercent / 2);

        var status =
            $"{overallPercent}% — pass {passNumber} of 2 — {FormatSeconds(seconds)} / {FormatSeconds(durationSeconds)}";

        List<string> details = [];
        if (fps is { Length: > 0 } && fps != "0.0")
            details.Add($"{fps} fps");
        if (bitrate is { Length: > 0 } and not "N/A")
            details.Add(bitrate);
        if (speed is { Length: > 0 })
            details.Add($"{speed} speed");

        var record = new ProgressRecord(
            1,
            $"Compress for Discord: {System.IO.Path.GetFileName(inputPath)}",
            status
        )
        {
            PercentComplete = overallPercent,
        };

        if (details.Count > 0)
            record.CurrentOperation = string.Join(" · ", details);

        if (TryParseSpeedMultiplier(speed, out var speedMultiplier) && speedMultiplier > 0)
            record.SecondsRemaining = (int)(Math.Max(0, durationSeconds - seconds) / speedMultiplier);

        WriteProgress(record);
    }

    private static string FormatDiagnostics(List<string> diagnosticLines) =>
        diagnosticLines.Count > 0
            ? $" ffmpeg said:{Environment.NewLine}{string.Join(Environment.NewLine, diagnosticLines)}"
            : string.Empty;

    private static bool TryParseField(string line, string prefix, out string value)
    {
        if (line.StartsWith(prefix, StringComparison.Ordinal))
        {
            value = line[prefix.Length..];
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryParseSpeedMultiplier(string speed, out double multiplier) =>
        double.TryParse(
            speed.EndsWith('x') ? speed[..^1] : string.Empty,
            CultureInfo.InvariantCulture,
            out multiplier
        );

    private static bool TryParseOutTime(string line, out double seconds)
    {
        if (OutTimePattern.Match(line) is { Success: true } match)
        {
            var hours = int.Parse(match.Groups["Hours"].Value, CultureInfo.InvariantCulture);
            var minutes = int.Parse(match.Groups["Minutes"].Value, CultureInfo.InvariantCulture);
            var wholeSeconds = int.Parse(match.Groups["Seconds"].Value, CultureInfo.InvariantCulture);
            var fraction = double.Parse("0." + match.Groups["Fraction"].Value, CultureInfo.InvariantCulture);
            seconds = hours * 3600 + minutes * 60 + wholeSeconds + fraction;
            return true;
        }

        seconds = 0;
        return false;
    }

    private static bool IsProgressField(string line) =>
        Array.Exists(_progressFieldPrefixes, prefix => line.StartsWith(prefix, StringComparison.Ordinal));

    private static string FormatSeconds(double seconds) =>
        TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"mm\:ss");

    private static int ResolveAudioBitrateKbps(double totalKbps, bool hasAudio)
    {
        if (!hasAudio)
            return 0;

        return totalKbps switch
        {
            >= 760 => 128,
            >= 520 => 96,
            _ => 64,
        };
    }

    private static (int MaxWidth, int MaxHeight) PickResolutionCap(
        int sourceWidth,
        int sourceHeight,
        int videoKbps,
        double targetBitsPerPixel,
        double fps
    )
    {
        var sourcePixels = (double)sourceWidth * sourceHeight;
        var maxPixels = videoKbps * 1000.0 / (targetBitsPerPixel * fps);
        var scale = Math.Sqrt(maxPixels / sourcePixels);

        if (scale >= 1)
            return (sourceWidth, sourceHeight);

        var width = (int)(Math.Round(sourceWidth * scale / 2) * 2);
        var height = (int)(Math.Round(sourceHeight * scale / 2) * 2);
        return (Math.Max(2, width), Math.Max(2, height));
    }

    private static double ParseFrameRate(string frameRate) =>
        frameRate?.Split('/') switch
        {
            [var num, var den]
                when double.TryParse(num, CultureInfo.InvariantCulture, out var n)
                    && double.TryParse(den, CultureInfo.InvariantCulture, out var d)
                    && d != 0
                => n / d,
            _ => 30,
        };

    private static bool IsSameFile(string pathA, string pathB) =>
        string.Equals(
            System.IO.Path.GetFullPath(pathA),
            System.IO.Path.GetFullPath(pathB),
            StringComparison.OrdinalIgnoreCase
        );

    private static void CleanupPassLog(string passLogBase)
    {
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
}
