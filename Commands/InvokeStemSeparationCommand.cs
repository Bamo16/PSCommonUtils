using PSCommonUtils.Enums;
using PSCommonUtils.Internal;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsLifecycle.Invoke, "StemSeparation", SupportsShouldProcess = true)]
public class InvokeStemSeparationCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public string InputFile { get; set; }

    [Parameter(Position = 1)]
    public string OutputDir { get; set; }

    [Parameter]
    public string ModelsDir { get; set; }

    [Parameter]
    [ValidateRange(2, 50)]
    public int Overlap { get; set; } = 8;

    [Parameter]
    public FfmpegLogLevel LogLevel { get; set; } = FfmpegLogLevel.Warning;

    [Parameter]
    public SwitchParameter KeepPasses { get; set; }

    [Parameter]
    public string FfmpegPath { get; set; } = "ffmpeg.exe";

    [Parameter]
    public string AudioSeparatorPath { get; set; } = "audio-separator.exe";

    private static readonly string[] _models =
    [
        "model_bs_roformer_ep_317_sdr_12.9755.ckpt",
        "model_bs_roformer_ep_368_sdr_12.9628.ckpt",
        "mel_band_roformer_kim_ft2_unwa.ckpt",
    ];

    protected override void ProcessRecord()
    {
        var resolvedInput = SessionState
            .Path.GetResolvedProviderPathFromPSPath(InputFile, out _)
            .First();
        var baseName = Path.GetFileNameWithoutExtension(resolvedInput);

        var outputDir = ResolveOutputDir();
        var modelsDir = ResolveModelsDir();

        if (
            !ShouldProcess(
                resolvedInput,
                $"Run {_models.Length}-pass ensemble stem separation (overlap={Overlap})"
            )
        )
            return;

        Directory.CreateDirectory(outputDir);
        Directory.CreateDirectory(modelsDir);

        var tempRoot = Path.Combine(Path.GetTempPath(), $"stem-ensemble-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var vocalStems = new List<string>();
            var instrumentalStems = new List<string>();

            for (int i = 0; i < _models.Length; i++)
            {
                var passNum = i + 1;
                var passDir = Path.Combine(tempRoot, $"pass_{passNum}");
                Directory.CreateDirectory(passDir);

                WriteVerbose(
                    $"[Invoke-StemSeparation] Pass {passNum}/{_models.Length}: {_models[i]}"
                );

                var (exitCode, stderr) = RunSeparationPass(
                    resolvedInput,
                    _models[i],
                    modelsDir,
                    passDir
                );
                if (exitCode != 0)
                {
                    var detail = string.IsNullOrWhiteSpace(stderr) ? "" : $"\n{stderr.Trim()}";
                    ThrowTerminatingError(
                        new ErrorRecord(
                            new InvalidOperationException(
                                $"audio-separator exited with code {exitCode} on pass {passNum} ({_models[i]}){detail}"
                            ),
                            "StemSeparationFailed",
                            ErrorCategory.OperationStopped,
                            resolvedInput
                        )
                    );
                    return;
                }

                var vocals = FindStem(passDir, isVocals: true);
                if (vocals == null)
                {
                    ThrowTerminatingError(
                        new ErrorRecord(
                            new FileNotFoundException(
                                $"No vocals stem found in pass {passNum} output: {passDir}"
                            ),
                            "VocalsStemNotFound",
                            ErrorCategory.ObjectNotFound,
                            passDir
                        )
                    );
                    return;
                }

                var instrumental = FindStem(passDir, isVocals: false);
                if (instrumental == null)
                {
                    ThrowTerminatingError(
                        new ErrorRecord(
                            new FileNotFoundException(
                                $"No instrumental/other stem found in pass {passNum} output: {passDir}"
                            ),
                            "InstrumentalStemNotFound",
                            ErrorCategory.ObjectNotFound,
                            passDir
                        )
                    );
                    return;
                }

                vocalStems.Add(vocals);
                instrumentalStems.Add(instrumental);
            }

            var vocalsOut = Path.Combine(outputDir, $"{baseName} (Vocal).flac");
            var instrumentalOut = Path.Combine(outputDir, $"{baseName} (Instrumental).flac");

            WriteVerbose($"[Invoke-StemSeparation] Mixing {vocalStems.Count} vocal stems");
            MixEnsemble(vocalStems, vocalsOut);

            WriteVerbose(
                $"[Invoke-StemSeparation] Mixing {instrumentalStems.Count} instrumental stems"
            );
            MixEnsemble(instrumentalStems, instrumentalOut);

            if (File.Exists(vocalsOut) && File.Exists(instrumentalOut))
            {
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    "[Invoke-StemSeparation] Done."
                );
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"  Vocals:       {vocalsOut}"
                );
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"  Instrumental: {instrumentalOut}"
                );
            }
        }
        finally
        {
            if (!KeepPasses)
            {
                try
                {
                    Directory.Delete(tempRoot, recursive: true);
                    WriteVerbose("[Invoke-StemSeparation] Cleaned up temp files.");
                }
                catch
                {
                    WriteWarning(
                        $"[Invoke-StemSeparation] Failed to clean up temp directory: {tempRoot}"
                    );
                }
            }
            else
            {
                Host.UI.WriteLine(
                    Host.UI.RawUI.ForegroundColor,
                    Host.UI.RawUI.BackgroundColor,
                    $"[Invoke-StemSeparation] Intermediate passes kept at: {tempRoot}"
                );
            }
        }
    }

    private (int ExitCode, string StdErr) RunSeparationPass(
        string inputFile,
        string model,
        string modelsDir,
        string passDir
    )
    {
        string[] args =
        [
            inputFile,
            "--model_filename",
            model,
            "--model_file_dir",
            modelsDir,
            "--output_dir",
            passDir,
            "--output_format",
            "FLAC",
            "--mdxc_overlap",
            Overlap.ToString(),
        ];

        return ProcessHelper.RunStreamingOutput(
            AudioSeparatorPath,
            args,
            line => WriteVerbose($"[audio-separator] {line}")
        );
    }

    private void MixEnsemble(List<string> stems, string outputPath)
    {
        var inputArgs = stems.SelectMany(s => (string[])["-i", s]);
        var filterInputs = string.Concat(Enumerable.Range(0, stems.Count).Select(i => $"[{i}:a]"));

        var args = new List<string>
        {
            "-hide_banner",
            "-loglevel",
            LogLevel.ToString().ToLowerInvariant(),
            "-stats",
        };

        args.AddRange(inputArgs);
        args.AddRange([
            "-filter_complex",
            $"{filterInputs}amix=inputs={stems.Count}:normalize=1",
            "-c:a",
            "flac",
            "-compression_level",
            "8",
            "-y",
            outputPath,
        ]);

        ProcessHelper.RunInteractive(FfmpegPath, args);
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
                    : Path.GetFileName(f)
                        .Contains("(Instrumental)", StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileName(f)
                            .Contains("(Other)", StringComparison.OrdinalIgnoreCase)
            );
}
