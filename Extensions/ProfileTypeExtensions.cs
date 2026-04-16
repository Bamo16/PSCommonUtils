using PSCommonUtils.Enums;

namespace PSCommonUtils.Extensions;

public static class ProfileTypeExtensions
{
    private static readonly string _userBase = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "PowerShell"
    );

    private static readonly string _systemBase = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "PowerShell",
        "7"
    );

    public static string GetPath(this ProfileType type) =>
        type switch
        {
            ProfileType.CurrentUserCurrentHost => Path.Combine(
                _userBase,
                "Microsoft.PowerShell_profile.ps1"
            ),
            ProfileType.CurrentUserAllHosts => Path.Combine(_userBase, "profile.ps1"),
            ProfileType.AllUsersCurrentHost => Path.Combine(
                _systemBase,
                "Microsoft.PowerShell_profile.ps1"
            ),
            ProfileType.AllUsersAllHosts => Path.Combine(_systemBase, "profile.ps1"),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
}
