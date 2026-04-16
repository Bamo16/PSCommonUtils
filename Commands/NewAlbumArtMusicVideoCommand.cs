using PSCommonUtils.Enums;
using PSCommonUtils.Internal;
using PSCommonUtils.Models;

namespace PSCommonUtils.Commands;

[Cmdlet(
    VerbsCommon.New,
    "AlbumArtMusicVideo",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.High
)]
public class NewAlbumArtMusicVideoCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    public string AudioPath { get; set; }

    [Parameter(Mandatory = true, Position = 1, ValueFromPipelineByPropertyName = true)]
    public string AlbumArtPath { get; set; }

    [Parameter(Position = 2, ValueFromPipelineByPropertyName = true)]
    public VideoType[] VideoType { get; init; } = [Enums.VideoType.Lossless];

    [Parameter(Position = 3, ValueFromPipelineByPropertyName = true)]
    public string OutputName { get; init; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string AacBitrate { get; init; } = "225k";

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public double FrameRate { get; init; } = 1;

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public int Crf { get; init; } = 20;

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public ScalingAlgorithm ScalingAlgorithm { get; init; } = ScalingAlgorithm.Lanczos;

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public SwitchParameter YouTubeCompatible { get; init; }

    protected override void ProcessRecord()
    {
        var resolvedAudio = SessionState
            .Path.GetResolvedProviderPathFromPSPath(AudioPath, out _)
            .First();
        var resolvedArt = SessionState
            .Path.GetResolvedProviderPathFromPSPath(AlbumArtPath, out _)
            .First();

        var audioInfo = ProbeFile(resolvedAudio);
        var artInfo = ProbeFile(resolvedArt);

        // VideoInfo safely returns 0 for missing fields — no KeyNotFoundException risk
        var artWidth = artInfo.VideoWidth;
        var artHeight = artInfo.VideoHeight;
        var audioDuration = audioInfo.DurationSeconds;
        var audioCodec = audioInfo.AudioCodec ?? "";

        var scalingFlag = ScalingAlgorithm switch
        {
            ScalingAlgorithm.FastBilinear => "fast_bilinear",
            _ => ScalingAlgorithm.ToString().ToLowerInvariant(),
        };

        var needsFilter = YouTubeCompatible || artHeight % 2 != 0 || artWidth % 2 != 0;

        var filterArgs = new List<string>();
        var videoStreamMap = "0:v";

        if (needsFilter)
        {
            var filterParts = new List<string>();

            if (YouTubeCompatible)
            {
                // Ensure even height, then pillarbox to 16:9
                var targetHeight = artHeight % 2 == 0 ? artHeight : artHeight + 1;
                filterParts.Add($"scale=-2:{targetHeight}:flags={scalingFlag}");
                filterParts.Add("pad=ih*16/9:ih:(ow-iw)/2:(oh-ih)/2:black");
                WriteVerbose(
                    "[New-AlbumArtMusicVideo] Applying 16:9 pillarboxing for YouTube compatibility."
                );
            }
            else
            {
                // Just ensure even dimensions
                filterParts.Add($"scale='trunc(iw/2)*2':'trunc(ih/2)*2':flags={scalingFlag}");
            }

            filterArgs.AddRange(["-filter_complex", $"[0:v]{string.Join(',', filterParts)}[v]"]);
            videoStreamMap = "[v]";
        }

        var baseArgs = new List<string>
        {
            "-framerate",
            FrameRate.ToString(),
            "-loop",
            "1",
            "-i",
            resolvedArt,
            "-i",
            resolvedAudio,
            "-t",
            audioDuration.ToString(),
            "-vcodec",
            "libx264",
            "-tune",
            "stillimage",
            "-preset",
            "slow",
            "-crf",
            Crf.ToString(),
            "-map",
            videoStreamMap,
            "-map",
            "1:a",
            "-pix_fmt",
            "yuv420p",
        };

        foreach (var type in VideoType.OrderByDescending(t => t))
        {
            var isLossless = type == Enums.VideoType.Lossless;
            var ext = isLossless ? ".mov" : ".mp4";

            var targetPath =
                string.IsNullOrWhiteSpace(OutputName) ? Path.ChangeExtension(resolvedAudio, ext)
                : Path.HasExtension(OutputName) ? Path.ChangeExtension(OutputName, ext)
                : $"{OutputName}{ext}";

            var action = File.Exists(targetPath) ? "Overwrite" : "Create";

            if (!ShouldProcess(targetPath, $"{action} video file"))
                continue;

            // Lossless: copy audio if already pcm/aac/mp3, otherwise transcode to pcm_s16le
            // Compressed: encode to AAC
            var typeArgs = isLossless
                ? new[]
                {
                    "-acodec",
                    audioCodec.Contains("pcm") || audioCodec is "aac" or "mp3"
                        ? "copy"
                        : "pcm_s16le",
                }
                : new[] { "-acodec", "aac", "-b:a", AacBitrate };

            var allArgs = new List<string>();
            allArgs.AddRange(baseArgs);
            allArgs.AddRange(filterArgs);
            allArgs.AddRange(typeArgs);
            allArgs.AddRange(["-y", targetPath]);

            WriteVerbose($"[New-AlbumArtMusicVideo] {type} -> {targetPath}");
            ProcessHelper.RunInteractive("ffmpeg", allArgs);
        }
    }

    private VideoInfo ProbeFile(string filePath)
    {
        string[] args =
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

        var json = ProcessHelper.CaptureOutput("ffprobe", args);
        return VideoInfo.FromJson(json);
    }
}
