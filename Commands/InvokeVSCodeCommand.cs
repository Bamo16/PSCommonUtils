using System.Diagnostics;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsLifecycle.Invoke, "VSCode")]
[Alias("code", "code-insiders")]
public class InvokeVSCodeCommand : PSCmdlet
{
    private static readonly string[] _candidates = ["code", "code-insiders"];

    [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("PSPath", "LiteralPath", "FullName")]
    public string Path { get; set; }

    [Parameter(Position = 1, ValueFromRemainingArguments = true)]
    public string[] Arguments { get; init; } = [];

    private string _exePath;

    protected override void BeginProcessing() =>
        _exePath =
            _candidates
                .Select(name => InvokeCommand.GetCommand(name, CommandTypes.Application)?.Source)
                .FirstOrDefault(source => !string.IsNullOrWhiteSpace(source))
            ?? throw new ItemNotFoundException("Unable to find code or code-insiders");

    protected override void ProcessRecord()
    {
        var path = Path ?? SessionState.Path.CurrentFileSystemLocation.Path;
        var startInfo = new ProcessStartInfo(_exePath, [path, .. Arguments])
        {
            UseShellExecute = false,
        };

        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {_exePath}");
    }
}
