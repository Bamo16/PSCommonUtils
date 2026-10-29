using PSCommonUtils.Enums;
using PSCommonUtils.Internal;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.Set, "AudioGain", SupportsShouldProcess = true)]
[OutputType(typeof(string))]
public class SetAudioGainCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("PSPath", "LiteralPath", "FullName")]
    public string[] Path { get; set; }

    [Parameter]
    public GainMethod GainMethod { get; init; } = GainMethod.Ebu;

    [Parameter]
    public SwitchParameter InPlace { get; init; }

    [Parameter(HelpMessage = "Specify a new extension to convert the output file type.")]
    [Alias("Extension")]
    public AudioFormat? OutputFormat { get; init; }

    protected override void ProcessRecord()
    {
        foreach (var file in Path)
        {
            var resolved = SessionState.Path.GetResolvedProviderPathFromPSPath(file, out _);
            foreach (var filePath in resolved)
                ProcessFile(filePath);
        }
    }

    private void ProcessFile(string filePath)
    {
        if (!File.Exists(filePath))
        {
            WriteWarning($"File not found: {filePath}");
            return;
        }

        var dir = System.IO.Path.GetDirectoryName(filePath);
        var baseName = System.IO.Path.GetFileNameWithoutExtension(filePath);
        var ext = OutputFormat is not null
            ? $".{OutputFormat.ToString().ToLowerInvariant()}"
            : System.IO.Path.GetExtension(filePath);

        var normalizedPath = System.IO.Path.Combine(dir, $"{baseName}.normalized{ext}");

        var filter = GainMethod switch
        {
            GainMethod.Ebu => "loudnorm=I=-14:TP=-1.5:LRA=11",
            GainMethod.ReplayGain => "volume=replaygain=track",
            GainMethod.Peak => "volume=1.0",
            _ => throw new ArgumentOutOfRangeException(nameof(GainMethod)),
        };

        if (!ShouldProcess(filePath, $"Set audio gain ({GainMethod})"))
            return;

        WriteVerbose($"[Set-AudioGain] Processing '{baseName}' ({GainMethod})");

        ProcessHelper.RunInteractive(
            "ffmpeg",
            ["-hide_banner", "-y", "-i", filePath, "-af", filter, normalizedPath]
        );

        if (!File.Exists(normalizedPath))
        {
            WriteWarning($"Operation failed for: {filePath}");
            return;
        }

        if (InPlace)
        {
            File.Delete(filePath);
            File.Move(normalizedPath, filePath);
            WriteVerbose($"[Set-AudioGain] Replaced: {filePath}");
            WriteObject(filePath);
        }
        else
        {
            WriteVerbose($"[Set-AudioGain] Created: {normalizedPath}");
            WriteObject(normalizedPath);
        }
    }
}
