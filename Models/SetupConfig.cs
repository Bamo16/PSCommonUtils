using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSCommonUtils.Models;

public class SetupConfig
{
    [JsonPropertyName("ffmpeg")]
    public FfmpegEntry Ffmpeg { get; set; }

    [JsonPropertyName("ytdlp")]
    public YtDlpEntry YtDlp { get; set; }

    [JsonPropertyName("audioSeparator")]
    public AudioSeparatorEntry AudioSeparator { get; set; }

    [JsonPropertyName("pathAdded")]
    public bool PathAdded { get; set; }

    private static readonly JsonSerializerOptions _opts = new() { WriteIndented = true };

    public static SetupConfig Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<SetupConfig>(File.ReadAllText(path), _opts) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, _opts));
        }
        catch { }
    }

    public class FfmpegEntry
    {
        [JsonPropertyName("ffmpegVersion")]
        public string FfmpegVersion { get; set; }

        [JsonPropertyName("release")]
        public string Release { get; set; }
    }

    public class YtDlpEntry
    {
        [JsonPropertyName("version")]
        public string Version { get; set; }
    }

    public class AudioSeparatorEntry
    {
        [JsonPropertyName("variant")]
        public string Variant { get; set; }

        [JsonPropertyName("version")]
        public string Version { get; set; }
    }
}
