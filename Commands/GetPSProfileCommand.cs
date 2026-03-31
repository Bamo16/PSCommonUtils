using PSCommonUtils.Enums;
using PSCommonUtils.Extensions;

namespace PSCommonUtils.Commands;

[Cmdlet(VerbsCommon.Get, "PSProfile")]
[Alias("profile")]
public class GetPSProfileCommand : PSCmdlet
{
    private static readonly ProfileType[] _allTypes = Enum.GetValues<ProfileType>();

    [Parameter(Position = 0)]
    public ProfileType[] Type { get; init; }

    protected override void ProcessRecord()
    {
        foreach (var type in Type ?? _allTypes)
        {
            var path = type.GetPath();
            var exists = File.Exists(path);

            // When no filter specified, only return profiles that exist on disk
            if (Type is null && !exists)
                continue;

            var result = new PSObject();
            result.Properties.Add(new PSNoteProperty("Type", type));
            result.Properties.Add(new PSNoteProperty("Path", path));
            result.Properties.Add(new PSAliasProperty("PSPath", "Path"));
            result.Properties.Add(new PSAliasProperty("LiteralPath", "Path"));
            result.Properties.Add(new PSAliasProperty("FullName", "Path"));
            result.Properties.Add(new PSNoteProperty("Exists", exists));

            WriteObject(result);
        }
    }
}
