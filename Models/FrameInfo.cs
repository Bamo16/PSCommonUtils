namespace PSCommonUtils.Models;

public class FrameInfo
{
    public bool KeyFrame { get; init; }
    public long BestEffortTimestamp { get; init; }
    public decimal BestEffortTimestampTime { get; init; }
    public char PictType { get; init; }

    public static FrameInfo FromCsvLine(string line, string[] headers)
    {
        var parts = line.Split(',');
        if (parts.Length < 2 || !parts[0].Equals("frame", StringComparison.OrdinalIgnoreCase))
            return null;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < parts.Length && i - 1 < headers.Length; i++)
            values[headers[i - 1]] = parts[i];

        return new FrameInfo
        {
            KeyFrame = values.GetValueOrDefault("key_frame") == "1",
            BestEffortTimestamp = long.TryParse(
                values.GetValueOrDefault("best_effort_timestamp"),
                out var ts
            )
                ? ts
                : 0,
            BestEffortTimestampTime = decimal.TryParse(
                values.GetValueOrDefault("best_effort_timestamp_time"),
                out var tst
            )
                ? tst
                : 0,
            PictType = values.GetValueOrDefault("pict_type") is { Length: > 0 } pt ? pt[0] : ' ',
        };
    }
}
