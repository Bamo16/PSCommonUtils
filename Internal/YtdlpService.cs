using System.Text.RegularExpressions;
using PSCommonUtils.Enums;
using PSCommonUtils.Models;

namespace PSCommonUtils.Internal;

internal class YtdlpStreamResult
{
    public string VideoUrl { get; init; }
    public string AudioUrl { get; init; }
    public YtdlpVideoInfo Metadata { get; init; }
}

internal class YtdlpAudioResult
{
    public string AudioUrl { get; init; }
    public YtdlpVideoInfo Metadata { get; init; }
}

internal static class YtdlpService
{
    private static readonly string _cacheDir = Path.Combine(
        Path.GetTempPath(),
        "PSCommonUtils",
        "ytdlp-cache"
    );

    // Matches the 11-character YouTube video ID in common URL formats
    private static readonly Regex _youTubeIdRegex = new(
        @"(?:v=|youtu\.be/|/embed/|/shorts/)([A-Za-z0-9_-]{11})",
        RegexOptions.Compiled
    );

    // Matches a Unix timestamp expire= query parameter in CDN URLs
    private static readonly Regex _expireRegex = new(@"[?&]expire=(\d+)", RegexOptions.Compiled);

    internal static YtdlpStreamResult ResolveStreams(
        string uri,
        string ytdlpPath,
        CookiesFromBrowser cookiesFromBrowser,
        JsRuntime jsRuntime,
        out string error
    )
    {
        error = null;
        var videoId = ParseVideoId(uri);

        Directory.CreateDirectory(_cacheDir);
        var cacheFile = Path.Combine(_cacheDir, $"{videoId}.json");

        if (File.Exists(cacheFile))
        {
            var cached = TryLoadCache(cacheFile);
            if (cached != null)
                return cached;
        }

        var args = BuildYtdlpArgs(uri, cookiesFromBrowser, jsRuntime);
        var (lines, stderr) = ProcessHelper.CaptureLinesEager(ytdlpPath, args);

        var jsonLine = lines.FirstOrDefault(l => l.TrimStart().StartsWith("{"));
        var httpLines = lines.Where(l => l.StartsWith("http")).ToList();

        if (jsonLine == null || httpLines.Count < 2)
        {
            error = stderr;
            return null;
        }

        var metadata = YtdlpVideoInfo.Deserialize(jsonLine);
        if (metadata == null)
            return null;

        var result = new YtdlpStreamResult
        {
            VideoUrl = httpLines[0],
            AudioUrl = httpLines[1],
            Metadata = metadata,
        };

        TrySaveCache(cacheFile, result);
        return result;
    }

    internal static YtdlpAudioResult ResolveAudio(
        string uri,
        string ytdlpPath,
        CookiesFromBrowser cookiesFromBrowser,
        JsRuntime jsRuntime,
        out string error,
        Action<string> verboseLog = null
    )
    {
        error = null;
        var videoId = ParseVideoId(uri);

        Directory.CreateDirectory(_cacheDir);
        var cacheFile = Path.Combine(_cacheDir, $"{videoId}-audio.json");

        if (File.Exists(cacheFile))
        {
            var cached = TryLoadAudioCache(cacheFile);
            if (cached != null)
                return cached;
        }

        var args = BuildAudioArgs(uri, cookiesFromBrowser, jsRuntime);
        verboseLog?.Invoke($"[yt-dlp] {ytdlpPath} {string.Join(" ", args)}");

        var (lines, stderr) = ProcessHelper.CaptureLinesEager(ytdlpPath, args);

        verboseLog?.Invoke($"[yt-dlp] stdout lines: {lines.Count}");
        for (var i = 0; i < Math.Min(lines.Count, 3); i++)
            verboseLog?.Invoke($"[yt-dlp] stdout[{i}]: {lines[i][..Math.Min(120, lines[i].Length)]}");
        if (!string.IsNullOrWhiteSpace(stderr))
            verboseLog?.Invoke($"[yt-dlp] stderr: {stderr.Trim()[..Math.Min(500, stderr.Trim().Length)]}");

        var jsonLine = lines.FirstOrDefault(l => l.TrimStart().StartsWith("{"));
        var audioUrl = lines.FirstOrDefault(l => l.StartsWith("http"));

        if (jsonLine == null || audioUrl == null)
        {
            error = stderr;
            return null;
        }

        var metadata = YtdlpVideoInfo.Deserialize(jsonLine);
        if (metadata == null)
            return null;

        var result = new YtdlpAudioResult { AudioUrl = audioUrl, Metadata = metadata };
        TrySaveAudioCache(cacheFile, result);
        return result;
    }

    private static string[] BuildAudioArgs(
        string uri,
        CookiesFromBrowser cookiesFromBrowser,
        JsRuntime jsRuntime
    )
    {
        var args = new List<string>
        {
            "-f",
            "bestaudio",
            "--no-playlist",
            "--no-warnings",
            "--dump-json",
            "--get-url",
        };

        if (cookiesFromBrowser != CookiesFromBrowser.None)
            args.AddRange([
                "--cookies-from-browser",
                cookiesFromBrowser.ToString().ToLowerInvariant(),
            ]);

        if (jsRuntime != JsRuntime.None)
            args.AddRange(["--js-runtime", jsRuntime.ToString().ToLowerInvariant()]);

        args.Add(uri);
        return [.. args];
    }

    private static bool IsAudioCacheEntryFresh(YtdlpAudioResult result)
    {
        var match = _expireRegex.Match(result.AudioUrl);
        if (!match.Success)
            return true;

        if (!long.TryParse(match.Groups[1].Value, out var expireUnix))
            return false;

        var expireUtc = DateTimeOffset.FromUnixTimeSeconds(expireUnix).UtcDateTime;
        return DateTime.UtcNow.AddMinutes(5) < expireUtc;
    }

    private static YtdlpAudioResult TryLoadAudioCache(string cacheFile)
    {
        try
        {
            var json = File.ReadAllText(cacheFile);
            var entry = System.Text.Json.JsonSerializer.Deserialize<AudioCacheEntry>(json);
            if (entry == null)
                return null;

            var result = new YtdlpAudioResult
            {
                AudioUrl = entry.AudioUrl,
                Metadata = YtdlpVideoInfo.Deserialize(entry.MetadataJson),
            };

            return IsAudioCacheEntryFresh(result) ? result : null;
        }
        catch
        {
            return null;
        }
    }

    private static void TrySaveAudioCache(string cacheFile, YtdlpAudioResult result)
    {
        try
        {
            var entry = new AudioCacheEntry
            {
                AudioUrl = result.AudioUrl,
                MetadataJson = System.Text.Json.JsonSerializer.Serialize(result.Metadata),
            };

            File.WriteAllText(cacheFile, System.Text.Json.JsonSerializer.Serialize(entry));
        }
        catch
        {
            // Cache write failure is non-fatal
        }
    }

    private class AudioCacheEntry
    {
        public string AudioUrl { get; set; }
        public string MetadataJson { get; set; }
    }

    private static string ParseVideoId(string uri)
    {
        var match = _youTubeIdRegex.Match(uri);
        if (match.Success)
            return match.Groups[1].Value;

        // Fall back to a hash of the full URL for non-YouTube URIs
        return Math.Abs(uri.GetHashCode()).ToString("x8");
    }

    private static string[] BuildYtdlpArgs(
        string uri,
        CookiesFromBrowser cookiesFromBrowser,
        JsRuntime jsRuntime
    )
    {
        var args = new List<string>
        {
            "-f",
            "bestvideo+bestaudio",
            "--no-playlist",
            "--no-warnings",
            "--dump-json",
            "--get-url",
        };

        if (cookiesFromBrowser != CookiesFromBrowser.None)
            args.AddRange([
                "--cookies-from-browser",
                cookiesFromBrowser.ToString().ToLowerInvariant(),
            ]);

        if (jsRuntime != JsRuntime.None)
            args.AddRange(["--js-runtime", jsRuntime.ToString().ToLowerInvariant()]);

        args.Add(uri);
        return [.. args];
    }

    private static bool IsCacheEntryFresh(YtdlpStreamResult result)
    {
        var urlToCheck = result.VideoUrl ?? result.AudioUrl;
        if (urlToCheck == null)
            return false;

        var match = _expireRegex.Match(urlToCheck);
        if (!match.Success)
            return true; // No expiry found — assume fresh

        if (!long.TryParse(match.Groups[1].Value, out var expireUnix))
            return false;

        var expireUtc = DateTimeOffset.FromUnixTimeSeconds(expireUnix).UtcDateTime;
        var marginUtc = DateTime.UtcNow.AddMinutes(5);

        return marginUtc < expireUtc;
    }

    private static YtdlpStreamResult TryLoadCache(string cacheFile)
    {
        try
        {
            var json = File.ReadAllText(cacheFile);
            var entry = System.Text.Json.JsonSerializer.Deserialize<CacheEntry>(json);
            if (entry == null)
                return null;

            var result = new YtdlpStreamResult
            {
                VideoUrl = entry.VideoUrl,
                AudioUrl = entry.AudioUrl,
                Metadata = YtdlpVideoInfo.Deserialize(entry.MetadataJson),
            };

            return IsCacheEntryFresh(result) ? result : null;
        }
        catch
        {
            return null;
        }
    }

    private static void TrySaveCache(string cacheFile, YtdlpStreamResult result)
    {
        try
        {
            var entry = new CacheEntry
            {
                VideoUrl = result.VideoUrl,
                AudioUrl = result.AudioUrl,
                MetadataJson = System.Text.Json.JsonSerializer.Serialize(result.Metadata),
            };

            var json = System.Text.Json.JsonSerializer.Serialize(entry);
            File.WriteAllText(cacheFile, json);
        }
        catch
        {
            // Cache write failure is non-fatal
        }
    }

    private class CacheEntry
    {
        public string VideoUrl { get; set; }
        public string AudioUrl { get; set; }
        public string MetadataJson { get; set; }
    }
}
