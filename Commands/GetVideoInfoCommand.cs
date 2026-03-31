using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.Get, "VideoInfo", DefaultParameterSetName = "Path")]
[OutputType(typeof(VideoInfo))]
public class GetVideoInfoCommand : PSCmdlet
{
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

    protected override void ProcessRecord()
    {
        var paths = (ParameterSetName == "LiteralPath" ? LiteralPath : Path).SelectMany(p =>
            SessionState.Path.GetResolvedProviderPathFromPSPath(p, out _)
        );

        foreach (var filePath in paths)
        {
            WriteVerbose($"[Get-VideoInfo] Probing: {filePath}");

            string[] args =
            [
                "-loglevel",
                "fatal",
                "-print_format",
                "json",
                "-show_error",
                "-show_format",
                "-show_streams",
                "-show_programs",
                "-show_chapters",
                "-show_private_data",
                filePath,
            ];

            var json = ProcessHelper.CaptureOutput("ffprobe", args);
            var info = VideoInfo.FromJson(json);
            WriteObject(info);
        }
    }
}
