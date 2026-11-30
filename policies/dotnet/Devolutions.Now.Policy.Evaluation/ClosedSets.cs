namespace Devolutions.Now.Policy.Evaluation;

/// <summary>What a request asks the broker to do with the package (§request-properties).</summary>
public enum Operation
{
    Install,
    Update,
    Uninstall,
}

/// <summary>A package manager (§managers).</summary>
/// <remarks>The broker builds commands for only some of them, and a request through another is unreadable.</remarks>
public enum Manager
{
    Winget,
    PowerShell,
    PowerShell7,
    Apt,
    Bun,
    Cargo,
    Chocolatey,
    Dnf,
    Dotnet,
    Flatpak,
    Homebrew,
    Npm,
    Pacman,
    Pip,
    Scoop,
    Snap,
    Vcpkg,
}

/// <summary>Where a package is installed for: one user or the whole machine (§request-properties).</summary>
public enum Scope
{
    User,
    Machine,
}

/// <summary>The architecture of the package (§request-properties).</summary>
public enum Architecture
{
    X86,
    X64,
    Arm64,
    Neutral,
}

/// <summary>Whether a request asks the broker to run it with administrator rights (§request-properties).</summary>
public enum Elevation
{
    NonElevated,
    Elevated,
}

/// <summary>An opt-in (§opt-ins).</summary>
/// <remarks>The order of the members is the order in which a decision names opt-ins.</remarks>
public enum OptIn
{
    Interactive,
    SkipHashCheck,
    CustomInstallLocation,
    CustomParameters,
    InstallerArguments,
    PrePostCommands,
    KillBeforeOperation,
    UninstallPrevious,
    NoUpgrade,
}

/// <summary>Whether WinGet receives the installer arguments through <c>--custom</c> (<c>Append</c>) or <c>--override</c> (<c>Replace</c>) (§manager-winget).</summary>
public enum InstallerArgumentsMode
{
    Append,
    Replace,
}

/// <summary>A validation error code (§errors).</summary>
public enum ErrorCode
{
    DocumentTooLarge,
    MalformedDocument,
    DuplicateKey,
    UnsupportedFormatVersion,
    MissingKey,
    UnknownKey,
    ConflictingKeys,
    WrongType,
    InvalidValue,
    DuplicateRuleId,
}

/// <summary>The check that produced a decision (§precedence), highest precedence first.</summary>
public enum Check
{
    UnreadableRequest,
    ValidityWindow,
    InstallLocation,
    MissingVersion,
    UntrustedSource,
    DenyRule,
    UngrantedOptIn,
    DefaultDeny,
    AllowRules,
}

/// <summary>Whether the policy lets the broker run a request, and the decision of a rule (§rules, §decision).</summary>
public enum Outcome
{
    Allow,
    Deny,
}

/// <summary>Parses the closed sets of the contract, whose values match only with their exact characters (§text-comparison).</summary>
internal static class ClosedSet
{
    /// <summary>Returns whether <paramref name="name"/> is spelled exactly as a member of <typeparamref name="T"/>.</summary>
    /// <remarks>
    /// <c>Enum.TryParse</c> is not used, because it accepts numbers and other cases.
    /// </remarks>
    internal static bool TryParse<T>(string? name, out T value)
        where T : struct, Enum
    {
        if (name is not null && Names<T>.ByName.TryGetValue(name, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Returns the contract's name for <paramref name="value"/>.</summary>
    internal static string NameOf<T>(T value)
        where T : struct, Enum => value.ToString();

    private static class Names<T>
        where T : struct, Enum
    {
        internal static readonly Dictionary<string, T> ByName = Build();

        private static Dictionary<string, T> Build()
        {
            Dictionary<string, T> byName = new(StringComparer.Ordinal);
            foreach (T value in Enum.GetValues<T>())
            {
                byName.Add(value.ToString(), value);
            }

            return byName;
        }
    }
}