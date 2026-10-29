using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSCommonUtils.Internal;

internal record PresetInfo(string Id, string Description);

internal static class PresetLoader
{
    private static IReadOnlyList<PresetInfo> _cache;
    private static readonly object _lock = new();

    private static readonly PresetInfo[] _fallback =
    [
        new("vocal_balanced", "Best overall vocal quality"),
        new("vocal_clean", "Minimal instrument bleed in vocals"),
        new("vocal_full", "Maximum vocal capture including harmonies"),
        new("vocal_rvc", "Optimized for RVC/AI voice training data"),
        new("instrumental_balanced", "Good balance of noise and fullness"),
        new("instrumental_clean", "Cleanest instrumentals with minimal vocal bleed"),
        new("instrumental_full", "Maximum instrument preservation"),
        new("instrumental_low_resource", "Fast ensemble for low VRAM"),
        new("karaoke", "Lead vocal removal"),
    ];

    internal static IReadOnlyList<PresetInfo> LoadVocalPresets() =>
        LoadPresets()
            .Where(p => p.Id.StartsWith("vocal_", StringComparison.OrdinalIgnoreCase))
            .ToArray();

    internal static IReadOnlyList<PresetInfo> LoadInstrumentalPresets() =>
        LoadPresets()
            .Where(p => p.Id.StartsWith("instrumental_", StringComparison.OrdinalIgnoreCase))
            .ToArray();

    internal static IReadOnlyList<PresetInfo> LoadPresets()
    {
        if (_cache != null)
            return _cache;

        lock (_lock)
        {
            if (_cache != null)
                return _cache;

            _cache = TryLoadFromDisk() ?? _fallback;
            return _cache;
        }
    }

    private static IReadOnlyList<PresetInfo> TryLoadFromDisk()
    {
        try
        {
            var json = FindPresetsJson();
            if (json == null)
                return null;

            var file = JsonSerializer.Deserialize<PresetsFile>(json);
            if (file?.Presets == null)
                return null;

            return file.Presets
                .Select(kv => new PresetInfo(kv.Key, kv.Value.Description ?? kv.Key))
                .ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static string FindPresetsJson()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        // uv tool cache: %LOCALAPPDATA%\uv\cache\archive-v0\{hash}\audio_separator\ensemble_presets.json
        var uvCacheRoot = Path.Combine(localAppData, "uv", "cache", "archive-v0");
        if (Directory.Exists(uvCacheRoot))
        {
            foreach (var dir in Directory.EnumerateDirectories(uvCacheRoot))
            {
                var candidate = Path.Combine(dir, "audio_separator", "ensemble_presets.json");
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);
            }
        }

        // pip/site-packages fallback
        var pythonPaths = new[]
        {
            Path.Combine(localAppData, "Programs", "Python"),
            Path.Combine(localAppData, "Packages"),
        };
        foreach (var root in pythonPaths)
        {
            if (!Directory.Exists(root))
                continue;
            var candidates = Directory.GetFiles(root, "ensemble_presets.json", SearchOption.AllDirectories);
            if (candidates.Length > 0)
                return File.ReadAllText(candidates[0]);
        }

        return null;
    }

    private class PresetsFile
    {
        [JsonPropertyName("presets")]
        public Dictionary<string, PresetDefinition> Presets { get; init; }
    }

    private class PresetDefinition
    {
        [JsonPropertyName("description")]
        public string Description { get; init; }
    }
}
