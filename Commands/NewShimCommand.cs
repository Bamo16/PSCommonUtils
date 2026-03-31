using System.Diagnostics;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.New, "Shim", SupportsShouldProcess = true)]
[Alias("shim")]
public class NewShimCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    public string Path { get; init; }

    [Parameter(Mandatory = true, Position = 1, ValueFromPipelineByPropertyName = true)]
    public string Target { get; init; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public SwitchParameter Gui { get; init; }

    private string _shimgenPath;

    protected override void BeginProcessing()
    {
        var chocolateyInstall = Environment.GetEnvironmentVariable("ChocolateyInstall");
        _shimgenPath = System.IO.Path.Combine(chocolateyInstall ?? "", "tools", "shimgen.exe");

        if (!File.Exists(_shimgenPath))
            throw new FileNotFoundException($"shimgen.exe not found at {_shimgenPath}");
    }

    protected override void ProcessRecord()
    {
        List<string> args = [$"--output=\"{Path}\"", $"--path=\"{Target}\""];

        if (Gui)
            args.Add("--gui");

        var argString = string.Join(' ', args);
        if (!ShouldProcess($"Arguments: {argString}", "Calling shimgen.exe"))
            return;

        var startInfo = new ProcessStartInfo(_shimgenPath, args) { UseShellExecute = false };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start shimgen.exe");

        process.WaitForExit();
    }
}
