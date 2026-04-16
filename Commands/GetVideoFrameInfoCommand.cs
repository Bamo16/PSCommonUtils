using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.Get, "VideoFrameInfo", DefaultParameterSetName = "Path")]
[OutputType(typeof(FrameInfo))]
public class GetVideoFrameInfoCommand : PSCmdlet
{
    private static readonly string[] _defaultFrameEntries =
    [
        "key_frame",
        "best_effort_timestamp",
        "best_effort_timestamp_time",
        "pict_type",
    ];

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
    public string[] FrameEntries { get; init; }

    protected override void ProcessRecord()
    {
        var entries = FrameEntries ?? _defaultFrameEntries;
        var paths =
            ParameterSetName == "LiteralPath"
                ? LiteralPath.SelectMany(p =>
                    SessionState.Path.GetResolvedProviderPathFromPSPath(p, out _)
                )
                : Path.SelectMany(p =>
                    SessionState.Path.GetResolvedProviderPathFromPSPath(p, out _)
                );

        foreach (var filePath in paths)
        {
            WriteVerbose($"[Get-VideoFrameInfo] Probing: {filePath}");

            string[] args =
            [
                "-v",
                "quiet",
                "-select_streams",
                "v",
                "-show_frames",
                "-show_entries",
                $"frame={string.Join(',', entries)}",
                "-print_format",
                "csv",
                filePath,
            ];

            foreach (var line in ProcessHelper.CaptureLines("ffprobe", args))
            {
                var frame = FrameInfo.FromCsvLine(line, entries);
                if (frame is not null)
                    WriteObject(frame);
            }
        }
    }
}
