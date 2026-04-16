namespace PSCommonUtils.Models;

public record VideoClipPreset
{
    public required string Name { get; init; }
    public required double MaxSizeMB { get; init; }
    public int MaxWidth { get; init; } = 1920;
    public int MaxHeight { get; init; } = 1080;
    public string VideoCodec { get; init; } = "libvpx-vp9";
    public string AudioCodec { get; init; } = "libopus";
    public int AudioBitrateKbps { get; init; } = 64;
    public string Deadline { get; init; } = "good";
    public int CpuUsed { get; init; } = 4;
    public string Container { get; init; } = "webm";

    public int CalculateVideoBitrateKbps(double durationSeconds) =>
        Math.Max(1, (int)((MaxSizeMB * 8 * 1024 / durationSeconds) - AudioBitrateKbps));

    public static VideoClipPreset Discord10MB { get; } =
        new() { Name = "Discord10MB", MaxSizeMB = 10.0 };
}
