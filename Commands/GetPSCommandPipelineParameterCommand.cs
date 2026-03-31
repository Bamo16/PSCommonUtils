namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.Get, "PSCommandPipelineParameter")]
public class GetPSCommandPipelineParameterCommand : PSCmdlet
{
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true
    )]
    [SupportsWildcards]
    [ValidateNotNullOrEmpty]
    public string[] Name { get; set; }

    protected override void ProcessRecord()
    {
        foreach (var name in Name)
        {
            var commands = InvokeCommand.GetCommands(
                name,
                CommandTypes.All,
                nameIsPattern: WildcardPattern.ContainsWildcardCharacters(name)
            );

            foreach (var command in commands)
            {
                if (command.Parameters is null)
                    continue;

                foreach (var param in command.Parameters.Values)
                {
                    var pipelineAttrs = param
                        .Attributes.OfType<ParameterAttribute>()
                        .Where(a => a.ValueFromPipeline || a.ValueFromPipelineByPropertyName)
                        .ToList();

                    if (pipelineAttrs.Count == 0)
                        continue;

                    var byValue = pipelineAttrs.Any(a => a.ValueFromPipeline);
                    var byPropertyName = pipelineAttrs.Any(a => a.ValueFromPipelineByPropertyName);

                    var parts = new List<string>();
                    if (byValue)
                        parts.Add("ByValue");
                    if (byPropertyName)
                        parts.Add("ByPropertyName");

                    var result = new PSObject();
                    result.TypeNames.Insert(0, "PSCommand.PipelineParameter");
                    result.Properties.Add(new PSNoteProperty("Command", command.Name));
                    result.Properties.Add(new PSNoteProperty("Name", param.Name));
                    result.Properties.Add(
                        new PSNoteProperty("PipelineInput", $"True ({string.Join(", ", parts)})")
                    );
                    result.Properties.Add(
                        new PSNoteProperty("Aliases", string.Join(", ", param.Aliases))
                    );
                    result.Properties.Add(new PSNoteProperty("Type", param.ParameterType));

                    WriteObject(result);
                }
            }
        }
    }
}
