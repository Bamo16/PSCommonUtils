using System.Collections.Concurrent;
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

    // Merges stdout and stderr onto the calling thread via a BlockingCollection so that
    // onLine (e.g. WriteVerbose) is always called on the cmdlet thread — required by PowerShell.
    // Returns the exit code and full combined output for error reporting.
    internal static (int ExitCode, string Output) RunStreamingOutput(
        string fileName,
        IEnumerable<string> args,
        Action<string> onLine
    )
    {
        var startInfo = new ProcessStartInfo(fileName, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        return RunStreamingOutput(startInfo, onLine);
    }

    // Overload that accepts a pre-built ProcessStartInfo — use when callers need to set
    // environment variables or other properties before launching.
    internal static (int ExitCode, string Output) RunStreamingOutput(
        ProcessStartInfo startInfo,
        Action<string> onLine
    )
    {
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {startInfo.FileName}");

        var queue = new BlockingCollection<string>();

        var outTask = Task.Run(() =>
        {
            while (process.StandardOutput.ReadLine() is { } line)
                queue.Add(line);
        });
        var errTask = Task.Run(() =>
        {
            while (process.StandardError.ReadLine() is { } line)
                queue.Add(line);
        });

        Task.Run(async () =>
        {
            await Task.WhenAll(outTask, errTask);
            queue.CompleteAdding();
        });

        var sb = new System.Text.StringBuilder();
        foreach (var line in queue.GetConsumingEnumerable())
        {
            onLine(line);
            sb.AppendLine(line);
        }

        process.WaitForExit();
        return (process.ExitCode, sb.ToString());
    }
}
