using PSCommonUtils.Internal;
using System.Text.RegularExpressions;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsLifecycle.Invoke, "StemSeparation", SupportsShouldProcess = true)]
public partial class InvokeStemSeparationCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public string InputFile { get; set; }

    [Parameter(Position = 1)]
    public string OutputDir { get; set; }

    [Parameter]
    public string ModelsDir { get; set; }

    [Parameter]
    [ArgumentCompleter(typeof(VocalPresetCompleter))]
    public string[] VocalPreset { get; set; }

    [Parameter]
    [ArgumentCompleter(typeof(InstrumentalPresetCompleter))]
    public string[] InstrumentalPreset { get; set; }

    [Parameter]
    public string AudioSeparatorPath { get; set; } = "audio-separator.exe";

    // Matches tqdm chunk progress: "  57%|######    | 18/32 [00:31<00:24, 1.75s/it]"
    [GeneratedRegex(@"(\d+)%\|[^\|]*\|\s*(\d+)/(\d+)\s*\[([^<]+)<([^\s,\]]+)")]
    private static partial Regex TqdmRegex();

    // Matches tqdm download progress: "  8%|7         | 70.7M/913M [00:00<00:08, 105MiB/s]"
    [GeneratedRegex(@"(\d+)%\|[^\|]*\|\s*([\d.]+\w*)/([\d.]+\w+)")]
    private static partial Regex TqdmDownloadRegex();

    private readonly CancellationTokenSource _cts = new();

    protected override void StopProcessing() => _cts.Cancel();

    protected override void ProcessRecord()
    {
        var vocalPresets = VocalPreset ?? [];
        var instrumentalPresets = InstrumentalPreset ?? [];

        if (vocalPresets.Length == 0 && instrumentalPresets.Length == 0)
        {
            ThrowTerminatingError(new ErrorRecord(
                new ArgumentException("Specify at least one of -VocalPreset or -InstrumentalPreset."),
                "NoPresetSpecified",
                ErrorCategory.InvalidArgument,
                null
            ));
            return;
        }

        var resolvedInput = SessionState
            .Path.GetResolvedProviderPathFromPSPath(InputFile, out _)
            .First();
        var baseName = Path.GetFileNameWithoutExtension(resolvedInput);
        var outputDir = ResolveOutputDir();
        var modelsDir = ResolveModelsDir();

        var presetSummary = string.Join(", ",
            vocalPresets.Select(p => $"vocals={p}")
                .Concat(instrumentalPresets.Select(p => $"instrumentals={p}")));

        if (!ShouldProcess(resolvedInput, $"Run stem separation ({presetSummary})"))
            return;

        Directory.CreateDirectory(outputDir);

        var totalPasses = vocalPresets.Length + instrumentalPresets.Length;
        var passWeight = 100 / totalPasses;
        var passIndex = 0;

        var tempRoot = Path.Combine(Path.GetTempPath(), $"stem-ensemble-{Guid.NewGuid():N}");

        try
        {
            var overall = new ProgressRecord(1, "Invoke-StemSeparation", "Starting...")
            {
                PercentComplete = 0,
            };

            foreach (var preset in vocalPresets)
            {
                if (_cts.IsCancellationRequested) return;

                var passDir = Path.Combine(tempRoot, preset);
                Directory.CreateDirectory(passDir);

                overall.StatusDescription = $"Vocals: {preset} (pass {passIndex + 1}/{totalPasses})";
                overall.PercentComplete = passIndex * passWeight;
                WriteProgress(overall);
                WriteVerbose($"[Invoke-StemSeparation] Vocal preset: {preset}");

                var (exit, output) = RunPresetPass(
                    resolvedInput, preset, modelsDir, passDir,
                    passLabel: $"Vocals ({preset})",
                    passStartPct: passIndex * passWeight,
                    passWeight: passWeight
                );

                if (exit != 0)
                {
                    ThrowTerminatingError(new ErrorRecord(
                        new InvalidOperationException(
                            $"audio-separator exited with code {exit} on vocal preset '{preset}'"
                            + (string.IsNullOrWhiteSpace(output) ? "" : $"\n{output.Trim()}")
                        ),
                        "StemSeparationFailed", ErrorCategory.OperationStopped, resolvedInput
                    ));
                    return;
                }

                var stemFile = FindStem(passDir, isVocals: true);
                if (stemFile == null)
                {
                    ThrowTerminatingError(new ErrorRecord(
                        new FileNotFoundException($"No vocals stem found in: {passDir}"),
                        "VocalsStemNotFound", ErrorCategory.ObjectNotFound, passDir
                    ));
                    return;
                }

                var outPath = Path.Combine(outputDir, $"{baseName} ({preset}).flac");
                File.Copy(stemFile, outPath, overwrite: true);
                Host.UI.WriteLine(ConsoleColor.Green, Host.UI.RawUI.BackgroundColor, $"  {outPath}");

                passIndex++;
            }

            foreach (var preset in instrumentalPresets)
            {
                if (_cts.IsCancellationRequested) return;

                var passDir = Path.Combine(tempRoot, preset);
                Directory.CreateDirectory(passDir);

                overall.StatusDescription = $"Instrumentals: {preset} (pass {passIndex + 1}/{totalPasses})";
                overall.PercentComplete = passIndex * passWeight;
                WriteProgress(overall);
                WriteVerbose($"[Invoke-StemSeparation] Instrumental preset: {preset}");

                var (exit, output) = RunPresetPass(
                    resolvedInput, preset, modelsDir, passDir,
                    passLabel: $"Instrumentals ({preset})",
                    passStartPct: passIndex * passWeight,
                    passWeight: passWeight
                );

                if (exit != 0)
                {
                    ThrowTerminatingError(new ErrorRecord(
                        new InvalidOperationException(
                            $"audio-separator exited with code {exit} on instrumental preset '{preset}'"
                            + (string.IsNullOrWhiteSpace(output) ? "" : $"\n{output.Trim()}")
                        ),
                        "StemSeparationFailed", ErrorCategory.OperationStopped, resolvedInput
                    ));
                    return;
                }

                var stemFile = FindStem(passDir, isVocals: false);
                if (stemFile == null)
                {
                    ThrowTerminatingError(new ErrorRecord(
                        new FileNotFoundException($"No instrumental stem found in: {passDir}"),
                        "InstrumentalStemNotFound", ErrorCategory.ObjectNotFound, passDir
                    ));
                    return;
                }

                var outPath = Path.Combine(outputDir, $"{baseName} ({preset}).flac");
                File.Copy(stemFile, outPath, overwrite: true);
                Host.UI.WriteLine(ConsoleColor.Green, Host.UI.RawUI.BackgroundColor, $"  {outPath}");

                passIndex++;
            }

            overall.RecordType = ProgressRecordType.Completed;
            WriteProgress(overall);

            Host.UI.WriteLine(ConsoleColor.Green, Host.UI.RawUI.BackgroundColor,
                "[Invoke-StemSeparation] Done.");
        }
        finally
        {
            _cts.Dispose();
            try { Directory.Delete(tempRoot, recursive: true); }
            catch { /* non-fatal */ }
        }
    }

    private (int ExitCode, string Output) RunPresetPass(
        string inputFile,
        string preset,
        string modelsDir,
        string passDir,
        string passLabel,
        int passStartPct,
        int passWeight
    )
    {
        var args = new List<string>
        {
            inputFile,
            "--ensemble_preset", preset,
            "--model_file_dir", modelsDir,
            "--output_dir", passDir,
            "--output_format", "FLAC",
        };

        return ProcessHelper.RunStreamingOutput(
            AudioSeparatorPath,
            args,
            line =>
            {
                if (_cts.IsCancellationRequested) return;

                var match = TqdmRegex().Match(line);
                if (match.Success)
                {
                    var tqdmPct = int.Parse(match.Groups[1].Value);
                    var current = match.Groups[2].Value;
                    var total = match.Groups[3].Value;
                    var remaining = match.Groups[5].Value;
                    var overallPct = passStartPct + tqdmPct * passWeight / 100;

                    WriteProgress(new ProgressRecord(1, "Invoke-StemSeparation", passLabel)
                    {
                        PercentComplete = overallPct,
                    });
                    WriteProgress(new ProgressRecord(2, "audio-separator", $"Chunk {current}/{total}")
                    {
                        PercentComplete = tqdmPct,
                        SecondsRemaining = ParseSeconds(remaining),
                        ParentActivityId = 1,
                    });
                }
                else
                {
                    var dlMatch = TqdmDownloadRegex().Match(line);
                    if (dlMatch.Success)
                    {
                        var pct = int.Parse(dlMatch.Groups[1].Value);
                        var downloaded = dlMatch.Groups[2].Value;
                        var total = dlMatch.Groups[3].Value;
                        WriteProgress(new ProgressRecord(2, "audio-separator", $"Downloading model {downloaded}/{total}")
                        {
                            PercentComplete = pct,
                            ParentActivityId = 1,
                        });
                    }
                    else
                    {
                        WriteVerbose($"[audio-separator] {line}");
                    }
                }
            },
            _cts.Token
        );
    }

    private static int ParseSeconds(string timeStr)
    {
        var parts = timeStr.Split(':');
        try
        {
            return parts.Length switch
            {
                2 => int.Parse(parts[0]) * 60 + (int)double.Parse(parts[1]),
                3 => int.Parse(parts[0]) * 3600 + int.Parse(parts[1]) * 60 + (int)double.Parse(parts[2]),
                _ => -1,
            };
        }
        catch
        {
            return -1;
        }
    }

    private string ResolveOutputDir()
    {
        if (string.IsNullOrEmpty(OutputDir))
            return SessionState.Path.CurrentFileSystemLocation.Path;

        return Path.IsPathRooted(OutputDir)
            ? OutputDir
            : Path.Combine(SessionState.Path.CurrentFileSystemLocation.Path, OutputDir);
    }

    private string ResolveModelsDir()
    {
        if (!string.IsNullOrEmpty(ModelsDir))
            return ModelsDir;

        var envDir = Environment.GetEnvironmentVariable("AUDIO_SEPARATOR_MODEL_DIR");
        if (!string.IsNullOrEmpty(envDir))
            return envDir;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "audio-separator",
            "models"
        );
    }

    private static string FindStem(string passDir, bool isVocals) =>
        Directory
            .GetFiles(passDir, "*.flac")
            .FirstOrDefault(f =>
                isVocals
                    ? Path.GetFileName(f).Contains("(Vocals)", StringComparison.OrdinalIgnoreCase)
                    : Path.GetFileName(f).Contains("(Instrumental)", StringComparison.OrdinalIgnoreCase)
                      || Path.GetFileName(f).Contains("(Other)", StringComparison.OrdinalIgnoreCase)
            );
}
