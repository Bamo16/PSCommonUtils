using System.Diagnostics;

namespace PSCommonUtils.Internal;

internal static class ProcessHelper
{
    internal static string CaptureOutput(string fileName, string[] args)
    {
        var startInfo = new ProcessStartInfo(fileName, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {fileName}");

        var stderrTask = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        stderrTask.GetAwaiter().GetResult();

        return stdout;
    }

    internal static IEnumerable<string> CaptureLines(string fileName, string[] args)
    {
        var startInfo = new ProcessStartInfo(fileName, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {fileName}");

        // Drain stderr on background to avoid deadlock
        var stderrTask = process.StandardError.ReadToEndAsync();

        while (process.StandardOutput.ReadLine() is { } line)
            yield return line;

        stderrTask.GetAwaiter().GetResult();
        process.WaitForExit();
    }

    // No stdout/stderr redirection — lets ffmpeg -stats write progress directly to the console.
    // Returns the process exit code so callers can detect failures.
    internal static int RunInteractive(string fileName, IEnumerable<string> args)
    {
        var startInfo = new ProcessStartInfo(fileName, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {fileName}");

        process.WaitForExit();
        return process.ExitCode;
    }
}
