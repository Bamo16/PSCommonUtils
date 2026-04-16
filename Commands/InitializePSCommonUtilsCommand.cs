using System.Collections.ObjectModel;
using System.Management.Automation.Host;
using PSCommonUtils.Enums;
using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsData.Initialize, "PSCommonUtils", SupportsShouldProcess = true)]
public class InitializePSCommonUtilsCommand : PSCmdlet
{
    [Parameter(HelpMessage = "Re-install tools that are already present without prompting.")]
    public SwitchParameter Force { get; set; }

    [Parameter(HelpMessage = "Skip ffmpeg installation.")]
    public SwitchParameter SkipFfmpeg { get; set; }

    [Parameter(HelpMessage = "Skip yt-dlp installation.")]
    public SwitchParameter SkipYtDlp { get; set; }

    [Parameter(HelpMessage = "Skip audio-separator installation.")]
    public SwitchParameter SkipAudioSeparator { get; set; }

    [Parameter(HelpMessage = "Add the managed bin directory to the user PATH without prompting.")]
    public SwitchParameter AddToPath { get; set; }

    [Parameter(
        HelpMessage = "Do not add the managed bin directory to the user PATH (skip prompt)."
    )]
    public SwitchParameter NoPathChange { get; set; }

    // Represents all decisions made during the planning phase.
    private record InstallPlan(
        bool Ffmpeg,
        bool YtDlp,
        bool AudioSeparator,
        AudioSeparatorVariant AudioSeparatorVariant,
        bool AddToPath
    );

    protected override void ProcessRecord()
    {
        var config = SetupConfig.Load(SetupHelper.ConfigPath);

        PrintHeader();

        var plan = BuildInstallPlan(config);

        if (!plan.Ffmpeg && !plan.YtDlp && !plan.AudioSeparator && !plan.AddToPath)
        {
            Host.UI.WriteLine("All selected tools are already installed. Use -Force to reinstall.");
            return;
        }

        PrintInstallSummary(plan);

        if (!ShouldProcess(SetupHelper.ManagedBinDir, "Install PSCommonUtils dependencies"))
            return;

        Directory.CreateDirectory(SetupHelper.ManagedBinDir);
        Directory.CreateDirectory(SetupHelper.TempDir);

        ExecutePlan(plan, config);
        config.Save(SetupHelper.ConfigPath);
        RefreshCurrentSession();
        PrintCompletionSummary(config, plan);
    }

    // ── Planning phase ────────────────────────────────────────────────────────

    private InstallPlan BuildInstallPlan(SetupConfig config)
    {
        Separator();

        var installFfmpeg =
            !SkipFfmpeg
            && ShouldInstall("ffmpeg", SetupHelper.FfmpegInstalled, config.Ffmpeg?.Release);
        var installYtDlp =
            !SkipYtDlp
            && ShouldInstall("yt-dlp", SetupHelper.YtDlpInstalled, config.YtDlp?.Version);
        var installAudioSep =
            !SkipAudioSeparator
            && ShouldInstall(
                "audio-separator",
                SetupHelper.AudioSepInstalled,
                config.AudioSeparator?.Version
            );

        AudioSeparatorVariant variant = AudioSeparatorVariant.Cpu;
        if (installAudioSep)
            variant = SelectAudioSeparatorVariant();

        var addPath = ShouldAddToPath();

        return new InstallPlan(installFfmpeg, installYtDlp, installAudioSep, variant, addPath);
    }

    private bool ShouldInstall(string toolName, bool isInstalled, string installedVersion)
    {
        if (!isInstalled)
        {
            Host.UI.WriteLine($"  {toolName, -20} Not installed.");
            return true;
        }

        var versionNote = installedVersion != null ? $" ({installedVersion})" : "";
        Host.UI.WriteLine($"  {toolName, -20} Already installed{versionNote}.");

        if (Force)
            return true;

        return PromptYesNo($"  Reinstall {toolName}?", defaultYes: false);
    }

    private AudioSeparatorVariant SelectAudioSeparatorVariant()
    {
        Separator();
        Host.UI.WriteLine("  Detecting GPU hardware...");

        var (detected, gpuName) = DetectGpu();
        var recommendation = detected switch
        {
            AudioSeparatorVariant.Cuda => "CUDA  (fastest — NVIDIA GPU)",
            AudioSeparatorVariant.DirectML => "DirectML  (fast — AMD/Intel GPU on Windows)",
            _ => "CPU only  (no dedicated GPU detected)",
        };

        Host.UI.WriteLine($"  Found:       {gpuName}");
        Host.UI.WriteLine($"  Recommended: {recommendation}");
        Host.UI.WriteLine("");

        var choices = new Collection<ChoiceDescription>
        {
            new("&CUDA", "NVIDIA GPU — fastest, requires CUDA drivers"),
            new("&DirectML", "AMD or Intel GPU — fast on Windows, no extra drivers needed"),
            new("&CPU only", "No GPU — slower but works everywhere"),
        };

        var defaultChoice = detected switch
        {
            AudioSeparatorVariant.Cuda => 0,
            AudioSeparatorVariant.DirectML => 1,
            _ => 2,
        };

        var choice = PromptForChoice(
            "audio-separator variant",
            "  Select the variant that matches your hardware:",
            choices,
            defaultChoice
        );

        return choice switch
        {
            0 => AudioSeparatorVariant.Cuda,
            1 => AudioSeparatorVariant.DirectML,
            _ => AudioSeparatorVariant.Cpu,
        };
    }

    private bool ShouldAddToPath()
    {
        if (NoPathChange)
            return false;
        if (AddToPath)
            return true;

        var alreadyOnPath = SetupHelper.IsOnUserPath(SetupHelper.ManagedBinDir);
        if (alreadyOnPath)
            return false;

        Separator();
        Host.UI.WriteLine("  Add the managed bin directory to your user PATH?");
        Host.UI.WriteLine($"  Directory: {SetupHelper.ManagedBinDir}");
        Host.UI.WriteLine(
            "  This lets all programs (not just PowerShell) find ffmpeg, yt-dlp, etc."
        );
        Host.UI.WriteLine("  You can undo this from System → Advanced → Environment Variables.");
        Host.UI.WriteLine("");

        return PromptYesNo("  Add to user PATH?", defaultYes: true);
    }

    // ── Execution phase ───────────────────────────────────────────────────────

    private void ExecutePlan(InstallPlan plan, SetupConfig config)
    {
        Separator();

        if (plan.Ffmpeg)
        {
            if (InstallFfmpeg(config))
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"  [OK] ffmpeg   → {SetupHelper.FfmpegExe}"
                );
            else
                WriteWarning("ffmpeg installation may be incomplete — check output above.");
        }

        if (plan.YtDlp)
        {
            if (InstallYtDlp(config))
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"  [OK] yt-dlp   → {SetupHelper.YtDlpExe}"
                );
            else
                WriteWarning("yt-dlp installation may be incomplete — check output above.");
        }

        if (plan.AudioSeparator)
        {
            if (InstallAudioSeparator(plan.AudioSeparatorVariant, config))
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"  [OK] audio-separator ({plan.AudioSeparatorVariant}) → {SetupHelper.AudioSepExe}"
                );
            else
                WriteWarning(
                    "audio-separator installation may be incomplete — check output above."
                );
        }

        if (plan.AddToPath)
        {
            SetupHelper.AddToUserPath(SetupHelper.ManagedBinDir);
            config.PathAdded = true;
            Host.UI.WriteLine(
                ConsoleColor.Green,
                Host.UI.RawUI.BackgroundColor,
                $"  [OK] Added {SetupHelper.ManagedBinDir} to user PATH."
            );
        }
    }

    private bool InstallFfmpeg(SetupConfig config)
    {
        WriteVerbose("[Initialize-PSCommonUtils] Querying NoMercy ffmpeg latest release...");

        try
        {
            var (url, ffmpegVersion, release) = Task.Run(() =>
                    SetupHelper.GetNomercyFfmpegLatestAsync()
                )
                .GetAwaiter()
                .GetResult();

            var zipPath = Path.Combine(SetupHelper.TempDir, "ffmpeg.zip");

            DownloadWithProgress(url, zipPath, $"ffmpeg (NoMercy {release})", activityId: 1);

            WriteVerbose("[Initialize-PSCommonUtils] Extracting ffmpeg, ffprobe, ffplay...");
            SetupHelper.ExtractFromZip(
                zipPath,
                SetupHelper.ManagedBinDir,
                ["ffmpeg.exe", "ffprobe.exe", "ffplay.exe"]
            );

            File.Delete(zipPath);

            config.Ffmpeg = new SetupConfig.FfmpegEntry
            {
                FfmpegVersion = ffmpegVersion,
                Release = release,
            };

            return SetupHelper.FfmpegInstalled;
        }
        catch (Exception ex)
        {
            WriteError(
                new ErrorRecord(ex, "FfmpegInstallFailed", ErrorCategory.NotInstalled, null)
            );
            return false;
        }
    }

    private bool InstallYtDlp(SetupConfig config)
    {
        try
        {
            WriteVerbose("[Initialize-PSCommonUtils] Querying yt-dlp latest version...");
            var version = Task.Run(() => SetupHelper.GetYtDlpLatestVersionAsync())
                .GetAwaiter()
                .GetResult();

            // GitHub's releases/latest/download redirect always points at the newest asset.
            var url = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
            DownloadWithProgress(url, SetupHelper.YtDlpExe, $"yt-dlp ({version})", activityId: 2);

            config.YtDlp = new SetupConfig.YtDlpEntry { Version = version };

            return SetupHelper.YtDlpInstalled;
        }
        catch (Exception ex)
        {
            WriteError(new ErrorRecord(ex, "YtDlpInstallFailed", ErrorCategory.NotInstalled, null));
            return false;
        }
    }

    private bool InstallAudioSeparator(AudioSeparatorVariant variant, SetupConfig config)
    {
        try
        {
            if (!SetupHelper.IsUvAvailable())
            {
                Host.UI.WriteLine("  uv not found — installing via official installer...");
                InstallUvSystem();

                if (!SetupHelper.IsUvAvailable())
                {
                    WriteError(
                        new ErrorRecord(
                            new InvalidOperationException(
                                "uv was not found on PATH after installation. "
                                    + "You may need to restart your terminal and re-run Initialize-PSCommonUtils."
                            ),
                            "UvInstallFailed",
                            ErrorCategory.NotInstalled,
                            null
                        )
                    );
                    return false;
                }

                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    "  [OK] uv installed."
                );
            }

            var extra = SetupHelper.GetPipExtra(variant);
            Host.UI.WriteLine($"  Installing audio-separator[{extra}] via uv...");
            Host.UI.WriteLine(
                "  (This downloads several hundred MB of Python packages on first run.)"
            );
            Host.UI.WriteLine("");

            var (exitCode, _) = SetupHelper.RunUvToolInstall(
                variant,
                line => Host.UI.WriteLine(line)
            );
            if (exitCode != 0)
            {
                WriteError(
                    new ErrorRecord(
                        new InvalidOperationException(
                            $"uv tool install exited with code {exitCode}."
                        ),
                        "AudioSepInstallFailed",
                        ErrorCategory.NotInstalled,
                        null
                    )
                );
                return false;
            }

            if (variant == AudioSeparatorVariant.Cuda)
            {
                Host.UI.WriteLine(
                    "  Installing CUDA-enabled PyTorch into audio-separator environment..."
                );
                var (torchExitCode, _) = SetupHelper.RunUvCudaTorchFix(line =>
                    Host.UI.WriteLine(line)
                );
                if (torchExitCode != 0)
                    WriteWarning(
                        "CUDA PyTorch install failed — audio-separator will run in CPU mode. "
                            + "Re-run Initialize-PSCommonUtils -SkipFfmpeg -SkipYtDlp -Force to retry."
                    );
            }

            var version = SetupHelper.GetInstalledVersion(SetupHelper.AudioSepExe);
            config.AudioSeparator = new SetupConfig.AudioSeparatorEntry
            {
                Variant = variant.ToString(),
                Version = version,
            };

            return SetupHelper.AudioSepInstalled;
        }
        catch (Exception ex)
        {
            WriteError(
                new ErrorRecord(ex, "AudioSepInstallFailed", ErrorCategory.NotInstalled, null)
            );
            return false;
        }
    }

    private void InstallUvSystem()
    {
        // Download the standalone zip — same approach as ffmpeg/yt-dlp, no installer script needed.
        var url =
            "https://github.com/astral-sh/uv/releases/latest/download/uv-x86_64-pc-windows-msvc.zip";
        var zipPath = Path.Combine(SetupHelper.TempDir, "uv.zip");

        DownloadWithProgress(url, zipPath, "uv", activityId: 3);

        // Extract to %USERPROFILE%\.local\bin — uv's conventional location on Windows.
        var uvBin = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local",
            "bin"
        );
        SetupHelper.ExtractFromZip(zipPath, uvBin, ["uv.exe", "uvx.exe"]);
        File.Delete(zipPath);

        // Persist to user PATH and apply immediately to the current process.
        SetupHelper.AddToUserPath(uvBin);
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!currentPath.Contains(uvBin, StringComparison.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable("PATH", $"{uvBin};{currentPath}");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private (AudioSeparatorVariant Variant, string GpuName) DetectGpu()
    {
        try
        {
            var results = InvokeCommand.InvokeScript(
                "@(Get-CimInstance -ClassName Win32_VideoController -ErrorAction SilentlyContinue "
                    + "| Select-Object -ExpandProperty Name)"
            );

            var names = results
                .Where(r => r?.BaseObject is string)
                .Select(r => (string)r.BaseObject)
                .ToList();

            var nvidia = names.FirstOrDefault(n =>
                n.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            );
            if (nvidia != null)
                return (AudioSeparatorVariant.Cuda, nvidia);

            var dml = names.FirstOrDefault(n =>
                n.Contains("AMD", StringComparison.OrdinalIgnoreCase)
                || n.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
                || n.Contains("Intel", StringComparison.OrdinalIgnoreCase)
            );
            if (dml != null)
                return (AudioSeparatorVariant.DirectML, dml);
        }
        catch (Exception ex)
        {
            WriteVerbose($"[Initialize-PSCommonUtils] GPU detection failed: {ex.Message}");
        }

        return (AudioSeparatorVariant.Cpu, "No dedicated GPU detected");
    }

    private void DownloadWithProgress(string url, string destPath, string label, int activityId)
    {
        var record = new ProgressRecord(activityId, $"Downloading {label}", "Starting...")
        {
            PercentComplete = 0,
        };
        WriteProgress(record);

        SetupHelper.DownloadFile(
            url,
            destPath,
            pct =>
            {
                record.PercentComplete = pct;
                record.StatusDescription = $"{pct}%";
                WriteProgress(record);
            }
        );

        record.RecordType = ProgressRecordType.Completed;
        WriteProgress(record);
    }

    private bool PromptYesNo(string prompt, bool defaultYes)
    {
        try
        {
            var choices = new Collection<ChoiceDescription> { new("&Yes"), new("&No") };
            var result = Host.UI.PromptForChoice("", prompt, choices, defaultYes ? 0 : 1);
            return result == 0;
        }
        catch
        {
            return defaultYes;
        }
    }

    private int PromptForChoice(
        string caption,
        string message,
        Collection<ChoiceDescription> choices,
        int defaultChoice
    )
    {
        try
        {
            return Host.UI.PromptForChoice(caption, message, choices, defaultChoice);
        }
        catch
        {
            return defaultChoice;
        }
    }

    // ── Session refresh ───────────────────────────────────────────────────────

    private void RefreshCurrentSession()
    {
        // Update PATH in the current process so managed binaries are immediately usable.
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!currentPath.Contains(SetupHelper.ManagedBinDir, StringComparison.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable(
                "PATH",
                $"{SetupHelper.ManagedBinDir};{currentPath}"
            );

        // Apply $PSDefaultParameterValues in the caller's session — same logic as the psm1
        // runs at import time, but the binaries didn't exist then.
        var sb = new System.Text.StringBuilder();

        if (SetupHelper.FfmpegInstalled)
        {
            sb.AppendLine(
                $"$global:PSDefaultParameterValues['*:FfmpegPath'] = '{SetupHelper.FfmpegExe}'"
            );
            sb.AppendLine(
                $"$global:PSDefaultParameterValues['*:FfplayPath'] = '{SetupHelper.FfplayExe}'"
            );
        }

        if (SetupHelper.YtDlpInstalled)
            sb.AppendLine(
                $"$global:PSDefaultParameterValues['*:YtdlpPath'] = '{SetupHelper.YtDlpExe}'"
            );

        if (SetupHelper.AudioSepInstalled)
            sb.AppendLine(
                $"$global:PSDefaultParameterValues['*:AudioSeparatorPath'] = '{SetupHelper.AudioSepExe}'"
            );

        if (sb.Length > 0)
        {
            try
            {
                InvokeCommand.InvokeScript(sb.ToString());
            }
            catch (Exception ex)
            {
                WriteVerbose($"[Initialize-PSCommonUtils] Session refresh failed: {ex.Message}");
            }
        }
    }

    // ── Output formatting ─────────────────────────────────────────────────────

    private void PrintHeader()
    {
        var fg = Host.UI.RawUI.ForegroundColor;
        var bg = Host.UI.RawUI.BackgroundColor;

        Host.UI.WriteLine("");
        Host.UI.WriteLine(ConsoleColor.Cyan, bg, "  PSCommonUtils Setup");
        Host.UI.WriteLine(ConsoleColor.Cyan, bg, "  ═══════════════════════════════════════════");
        Host.UI.WriteLine(fg, bg, $"  Installing tools to: {SetupHelper.ManagedBinDir}");
        Host.UI.WriteLine("");
        Host.UI.WriteLine(fg, bg, "  Checking installed tools...");
    }

    private void PrintInstallSummary(InstallPlan plan)
    {
        Separator();
        Host.UI.WriteLine("  Ready to install:");
        if (plan.Ffmpeg)
            Host.UI.WriteLine("    • ffmpeg, ffprobe, ffplay  (NoMercy build)");
        if (plan.YtDlp)
            Host.UI.WriteLine("    • yt-dlp");
        if (plan.AudioSeparator)
            Host.UI.WriteLine(
                $"    • audio-separator  [{SetupHelper.GetPipExtra(plan.AudioSeparatorVariant)}]"
            );
        if (plan.AddToPath)
            Host.UI.WriteLine($"    • Add {SetupHelper.ManagedBinDir} to user PATH");
    }

    private void PrintCompletionSummary(SetupConfig config, InstallPlan plan)
    {
        Separator();
        Host.UI.WriteLine(ConsoleColor.Cyan, Host.UI.RawUI.BackgroundColor, "  Setup complete!");
        Host.UI.WriteLine("");

        if (config.Ffmpeg != null)
            Host.UI.WriteLine(
                $"  ffmpeg           {config.Ffmpeg.FfmpegVersion}  ({config.Ffmpeg.Release})"
            );
        if (config.YtDlp != null)
            Host.UI.WriteLine($"  yt-dlp           {config.YtDlp.Version}");
        if (config.AudioSeparator != null)
            Host.UI.WriteLine(
                $"  audio-separator  {config.AudioSeparator.Version}  [{config.AudioSeparator.Variant}]"
            );

        Host.UI.WriteLine("");

        if (plan.AddToPath || config.PathAdded)
            Host.UI.WriteLine(
                "  PATH updated — other applications will see the new binaries after restarting their terminals."
            );
        Host.UI.WriteLine("  Your current PowerShell session is ready to use.");

        Host.UI.WriteLine("");
    }

    private void Separator() =>
        Host.UI.WriteLine(
            Host.UI.RawUI.ForegroundColor,
            Host.UI.RawUI.BackgroundColor,
            "  ───────────────────────────────────────────"
        );
}
