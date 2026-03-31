using System.Collections.Specialized;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.New, "NameValueCollection")]
[OutputType(typeof(NameValueCollection))]
public class NewNameValueCollectionCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true)]
    public KeyValuePair<string, object> InputObject { get; set; }

    private NameValueCollection _result;

    protected override void BeginProcessing() =>
        _result = new NameValueCollection();

    protected override void ProcessRecord() =>
        _result.Add(InputObject.Key, InputObject.Value?.ToString());

    protected override void EndProcessing() =>
        WriteObject(_result);
}
