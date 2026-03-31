using System.Collections;
using System.Web;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.New, "Uri")]
[OutputType(typeof(Uri))]
public class NewUriCommand : PSCmdlet
{
    [Parameter(
        ParameterSetName = "WithBase",
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true
    )]
    public Uri BaseUri { get; set; }

    [Parameter(Position = 1, ValueFromPipelineByPropertyName = true)]
    [Alias("Path")]
    public string RelativePath { get; init; } = "/";

    [Parameter(Position = 2, ValueFromPipelineByPropertyName = true)]
    public IDictionary QueryParameters { get; init; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string Scheme { get; init; }

    [Parameter(
        ParameterSetName = "WithoutBase",
        Mandatory = true,
        ValueFromPipelineByPropertyName = true
    )]
    [Parameter(ParameterSetName = "WithBase", ValueFromPipelineByPropertyName = true)]
    [Alias("Host")]
    public string HostName { get; init; }

    [Parameter(ValueFromPipelineByPropertyName = true)]
    public int Port { get; init; } = -1;

    protected override void ProcessRecord()
    {
        var merged = HttpUtility.ParseQueryString(BaseUri?.Query ?? string.Empty);

        if (QueryParameters is not null)
        {
            foreach (DictionaryEntry entry in QueryParameters)
            {
                var key = entry.Key?.ToString();
                if (entry.Value is IEnumerable values and not string)
                {
                    foreach (var value in values)
                        merged.Add(key, value?.ToString());
                }
                else
                {
                    merged.Add(key, entry.Value?.ToString());
                }
            }
        }

        var basePath = (BaseUri?.AbsolutePath ?? string.Empty).TrimEnd('/');
        var relative = RelativePath.TrimStart('/');

        var builder = new UriBuilder
        {
            Scheme = Scheme ?? BaseUri?.Scheme ?? "https",
            Host = HostName ?? BaseUri?.Host ?? "localhost",
            Port = MyInvocation.BoundParameters.ContainsKey(nameof(Port))
                ? Port
                : BaseUri?.Port ?? -1,
            Path = $"{basePath}/{relative}",
            Query = merged.ToString(),
        };

        WriteObject(builder.Uri);
    }
}
