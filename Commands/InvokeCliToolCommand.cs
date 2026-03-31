using System.Diagnostics;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsLifecycle.Invoke, "CliTool")]
public class InvokeCliToolCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Name { get; init; }

    [Parameter(Position = 1)]
    [Alias("Arguments")]
    public string[] ArgumentList { get; init; } = [];

    [Parameter]
    public string[] PrependArguments { get; init; } = [];

    [Parameter]
    public string[] AppendArguments { get; init; } = [];

    [Parameter(ValueFromPipeline = true)]
    public string PipelineInput { get; set; }

    protected override void ProcessRecord()
    {
        string[] finalArgs = [.. PrependArguments, .. ArgumentList, .. AppendArguments];

        WriteVerbose($"[{MyInvocation.MyCommand.Name}] {Name} {string.Join(' ', finalArgs)}");

        var startInfo = new ProcessStartInfo(Name, finalArgs)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = PipelineInput is not null,
        };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {Name}");

        if (PipelineInput is not null)
        {
            process.StandardInput.Write(PipelineInput);
            process.StandardInput.Close();
        }

        var stderrTask = Task.Run(() =>
        {
            while (process.StandardError.ReadLine() is { } line)
                Host.UI.WriteErrorLine(line);
        });

        while (process.StandardOutput.ReadLine() is { } line)
            WriteObject(line);

        stderrTask.GetAwaiter().GetResult();
        process.WaitForExit();
    }
}
