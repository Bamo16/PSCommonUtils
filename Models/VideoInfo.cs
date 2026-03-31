using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSCommonUtils.Models;

public class VideoInfo
{
    // File
    public string FileName { get; init; }
    public string Format { get; init; }
    public long BitRate { get; init; }
    public int StreamCount { get; init; }
    public long FileSize { get; init; }
    public double FileSizeKB => Math.Round(FileSize / 1024.0, 3);
    public double FileSizeMB => Math.Round(FileSize / (1024.0 * 1024.0), 3);
    public decimal DurationSeconds { get; init; }
    public TimeSpan Duration => TimeSpan.FromSeconds((double)DurationSeconds);

    // Video
    public string VideoCodec { get; init; }
    public string VideoCodecLongName { get; init; }
    public int VideoWidth { get; init; }
    public int VideoHeight { get; init; }
    public string VideoPixelFormat { get; init; }
    public string VideoFrameRate { get; init; }
    public decimal VideoDuration { get; init; }
    public int VideoBitDepth { get; init; }
    public long VideoFrames { get; init; }
    public string VideoColorSpace { get; init; }
    public string VideoColorRange { get; init; }
    public long VideoBitRate { get; init; }

    // Audio
    public string AudioCodec { get; init; }
    public string AudioCodecLongName { get; init; }
    public string AudioChannelLayout { get; init; }
    public int AudioSampleRate { get; init; }
    public decimal AudioDuration { get; init; }
    public long AudioBitRate { get; init; }

    public static VideoInfo FromJson(string json)
    {
        var data =
            JsonSerializer.Deserialize<FfprobeOutput>(json, _jsonOptions)
            ?? throw new InvalidOperationException("Failed to parse ffprobe output");
        var video = data.Streams?.FirstOrDefault(s =>
            s.CodecType?.Equals("video", StringComparison.OrdinalIgnoreCase) == true
        );
        var audio = data.Streams?.FirstOrDefault(s =>
            s.CodecType?.Equals("audio", StringComparison.OrdinalIgnoreCase) == true
        );

        return new VideoInfo
        {
            FileName = data.Format?.Filename,
            Format = data.Format?.FormatLongName,
            BitRate = ParseLong(data.Format?.BitRate),
            StreamCount = ParseInt(data.Format?.NbStreams),
            FileSize = ParseLong(data.Format?.Size),
            DurationSeconds = ParseDecimal(data.Format?.Duration),

            VideoCodec = video?.CodecName,
            VideoCodecLongName = video?.CodecLongName,
            VideoWidth = ParseInt(video?.Width),
            VideoHeight = ParseInt(video?.Height),
            VideoPixelFormat = video?.PixFmt,
            VideoFrameRate = video?.AvgFrameRate,
            VideoDuration = ParseDecimal(video?.Duration),
            VideoBitDepth = ParseInt(video?.BitsPerRawSample),
            VideoFrames = ParseLong(video?.NbFrames),
            VideoColorSpace = video?.ColorSpace,
            VideoColorRange = video?.ColorRange,
            VideoBitRate = ParseLong(video?.BitRate),

            AudioCodec = audio?.CodecName,
            AudioCodecLongName = audio?.CodecLongName,
            AudioChannelLayout = audio?.ChannelLayout,
            AudioSampleRate = ParseInt(audio?.SampleRate),
            AudioDuration = ParseDecimal(audio?.Duration),
            AudioBitRate = ParseLong(audio?.BitRate),
        };
    }

    private static long ParseLong(object value) =>
        long.TryParse(value?.ToString(), out var result) ? result : 0;

    private static int ParseInt(object value) =>
        int.TryParse(value?.ToString(), out var result) ? result : 0;

    private static decimal ParseDecimal(object value) =>
        decimal.TryParse(value?.ToString(), out var result) ? result : 0;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}

file class FfprobeOutput
{
    [JsonPropertyName("format")]
    public FfprobeFormat Format { get; init; }

    [JsonPropertyName("streams")]
    public FfprobeStream[] Streams { get; init; }
}

file class FfprobeFormat
{
    [JsonPropertyName("filename")]
    public string Filename { get; init; }

    [JsonPropertyName("format_long_name")]
    public string FormatLongName { get; init; }

    [JsonPropertyName("bit_rate")]
    public object BitRate { get; init; }

    [JsonPropertyName("nb_streams")]
    public object NbStreams { get; init; }

    [JsonPropertyName("size")]
    public object Size { get; init; }

    [JsonPropertyName("duration")]
    public object Duration { get; init; }
}

file class FfprobeStream
{
    [JsonPropertyName("codec_type")]
    public string CodecType { get; init; }

    [JsonPropertyName("codec_name")]
    public string CodecName { get; init; }

    [JsonPropertyName("codec_long_name")]
    public string CodecLongName { get; init; }

    [JsonPropertyName("width")]
    public object Width { get; init; }

    [JsonPropertyName("height")]
    public object Height { get; init; }

    [JsonPropertyName("pix_fmt")]
    public string PixFmt { get; init; }

    [JsonPropertyName("avg_frame_rate")]
    public string AvgFrameRate { get; init; }

    [JsonPropertyName("duration")]
    public object Duration { get; init; }

    [JsonPropertyName("bits_per_raw_sample")]
    public object BitsPerRawSample { get; init; }

    [JsonPropertyName("nb_frames")]
    public object NbFrames { get; init; }

    [JsonPropertyName("color_space")]
    public string ColorSpace { get; init; }

    [JsonPropertyName("color_range")]
    public string ColorRange { get; init; }

    [JsonPropertyName("bit_rate")]
    public object BitRate { get; init; }

    [JsonPropertyName("channel_layout")]
    public string ChannelLayout { get; init; }

    [JsonPropertyName("sample_rate")]
    public object SampleRate { get; init; }
}
