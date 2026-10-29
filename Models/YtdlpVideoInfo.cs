using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSCommonUtils.Models;

public class YtdlpVideoInfo
{
    [JsonPropertyName("id")]
    public string Id { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; }

    [JsonPropertyName("uploader")]
    public string Uploader { get; init; }

    [JsonPropertyName("duration")]
    public double? Duration { get; init; }

    [JsonPropertyName("width")]
    public int? Width { get; init; }

    [JsonPropertyName("height")]
    public int? Height { get; init; }

    [JsonPropertyName("fps")]
    public double? Fps { get; init; }

    [JsonPropertyName("vcodec")]
    public string Vcodec { get; init; }

    [JsonPropertyName("acodec")]
    public string Acodec { get; init; }

    [JsonPropertyName("url")]
    public string Url { get; init; }

    [JsonPropertyName("format_id")]
    public string FormatId { get; init; }

    [JsonPropertyName("abr")]
    public double? Abr { get; init; }

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static YtdlpVideoInfo Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<YtdlpVideoInfo>(json, _jsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
