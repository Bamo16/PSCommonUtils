using System.Globalization;
using System.Text.RegularExpressions;
using PSCommonUtils.Enums;
using PSCommonUtils.Internal;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsData.Export, "YouTubeAudio", SupportsShouldProcess = true)]
public class ExportYouTubeAudioCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    [Alias("Uri")]
    public string[] VideoUrlOrId { get; set; } = [];

    [Parameter]
    public string FileName { get; set; }

    [Parameter]
    public AudioFormat AudioFormat { get; set; } = AudioFormat.Flac;

    [Parameter]
    public FfmpegLogLevel LogLevel { get; set; } = FfmpegLogLevel.Warning;

    [Parameter]
    public CookiesFromBrowser CookiesFromBrowser { get; set; } = CookiesFromBrowser.Firefox;

    [Parameter]
    public JsRuntime JsRuntime { get; set; } = JsRuntime.Node;

    [Parameter]
    public SwitchParameter Normalize { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    [Parameter]
    public string YtdlpPath { get; set; } = "yt-dlp.exe";

    [Parameter]
    public string FfmpegPath { get; set; } = "ffmpeg.exe";

    private static readonly Regex _videoIdRegex = new(
        @"^(?:(?:(?:https?:\/\/)?(?:(?:www|music|m)\.)?)?(?:youtube\.com|youtu\.be)(?:\S*?(?:\?v=|\/)))?(?<VideoId>[0-9A-Za-z_-]{11})(?:[&?].*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase
    );

    private static readonly HashSet<char> _invalidFileNameChars =
    [
        .. Path.GetInvalidFileNameChars(),
    ];

    protected override void ProcessRecord()
    {
        foreach (var video in VideoUrlOrId)
        {
            var targetUrl = _videoIdRegex.Match(video).Groups["VideoId"]
                is { Success: true, Value: { } videoId }
                ? $"https://music.youtube.com/watch?v={videoId}"
                : video;

            var audio = YtdlpService.ResolveAudio(
                targetUrl,
                YtdlpPath,
                CookiesFromBrowser,
                JsRuntime,
                out var ytdlpError,
                WriteVerbose
            );
            if (audio == null)
            {
                WriteWarning($"Failed to retrieve audio info for: {targetUrl}");
                if (!string.IsNullOrWhiteSpace(ytdlpError))
                    WriteWarning(ytdlpError.Trim());
                continue;
            }

            var cleanArtist = SanitizeFileName(audio.Metadata.Uploader ?? "Unknown Artist");
            var cleanTitle = SanitizeFileName(audio.Metadata.Title ?? "Unknown Title");

            var extension = AudioFormat.ToString().ToLowerInvariant();
            var audioCodec = AudioFormat switch
            {
                AudioFormat.M4a => "aac",
                AudioFormat.Mp3 => "libmp3lame",
                AudioFormat.Wav => "pcm_s16le",
                _ => extension,
            };

            var outputPath = MyInvocation.BoundParameters.ContainsKey(nameof(FileName))
                ? $"{FileName}.{extension}"
                : $"{cleanArtist}-{cleanTitle}.{extension}";

            if (File.Exists(outputPath) && !Force)
            {
                WriteVerbose($"File already exists, skipping: {outputPath}");
                continue;
            }

            var sourceCodec = audio.Metadata.Acodec ?? "unknown";
            var sourceBitrate =
                audio.Metadata.Abr?.ToString(CultureInfo.InvariantCulture) ?? "unknown";

            var ffmpegArgs = new List<string>
            {
                "-hide_banner",
                "-loglevel",
                LogLevel.ToString().ToLowerInvariant(),
                "-stats",
                "-i",
                audio.AudioUrl,
                "-id3v2_version",
                "3",
                "-write_id3v2",
                "1",
                "-metadata",
                $"source_codec={sourceCodec}",
                "-metadata",
                $"source_bitrate={sourceBitrate}",
                "-metadata",
                $"source_url={targetUrl}",
            };

            if (Normalize)
            {
                ffmpegArgs.Add("-af");
                ffmpegArgs.Add("loudnorm=I=-14:TP=-1.5:LRA=11");
            }

            ffmpegArgs.Add("-c:a");
            ffmpegArgs.Add(audioCodec);

            if (AudioFormat == AudioFormat.Mp3)
            {
                ffmpegArgs.Add("-b:a");
                ffmpegArgs.Add("320k");
            }

            ffmpegArgs.Add("-y");
            ffmpegArgs.Add(outputPath);

            if (ShouldProcess(outputPath, "Export YouTube audio"))
            {
                ProcessHelper.RunInteractive(FfmpegPath, ffmpegArgs);
            }

            if (File.Exists(outputPath))
            {
                Host.UI.WriteLine(
                    ConsoleColor.Green,
                    Host.UI.RawUI.BackgroundColor,
                    $"[Export-YouTubeAudio] Exported: {outputPath}"
                );
                WriteObject(outputPath);
            }
        }
    }

    private static string SanitizeFileName(string value) =>
        string.Concat(value.Where(c => !_invalidFileNameChars.Contains(c)));
}
