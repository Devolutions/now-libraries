using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class ClosedSetTests
{
    // oracle: contract policies/CONTRACT.policy.md §managers, the list of manager identifiers.
    [Fact]
    public void ManagersAreTheContractsIdentifiers()
    {
        Assert.Equal(
            ["Winget", "PowerShell", "PowerShell7", "Apt", "Bun", "Cargo", "Chocolatey", "Dnf", "Dotnet", "Flatpak", "Homebrew", "Npm", "Pacman", "Pip", "Scoop", "Snap", "Vcpkg"],
            Names<Manager>());
    }

    // oracle: contract policies/CONTRACT.policy.md §opt-ins, "its order is the order in which a decision names them".
    [Fact]
    public void OptInsKeepTheOrderOfTheTable()
    {
        Assert.Equal(
            ["Interactive", "SkipHashCheck", "CustomInstallLocation", "CustomParameters", "InstallerArguments", "PrePostCommands", "KillBeforeOperation", "UninstallPrevious", "NoUpgrade"],
            Names<OptIn>());
    }

    // oracle: contract policies/CONTRACT.policy.md §errors and §precedence, the closed sets of error codes and checks, with the checks in precedence order.
    [Fact]
    public void ErrorCodesAndChecksAreTheContractsNames()
    {
        Assert.Equal(
            ["DocumentTooLarge", "MalformedDocument", "DuplicateKey", "UnsupportedFormatVersion", "MissingKey", "UnknownKey", "ConflictingKeys", "WrongType", "InvalidValue", "DuplicateRuleId"],
            Names<ErrorCode>());
        Assert.Equal(
            ["UnreadableRequest", "ValidityWindow", "InstallLocation", "MissingVersion", "UntrustedSource", "DenyRule", "UngrantedOptIn", "DefaultDeny", "AllowRules"],
            Names<Check>());
    }

    // oracle: contract policies/CONTRACT.policy.md §request-properties and §rules, the values of operations, scopes, architectures, elevations, outcomes and installer argument modes.
    [Fact]
    public void PropertyValuesAreTheContractsNames()
    {
        Assert.Equal(["Install", "Update", "Uninstall"], Names<Operation>());
        Assert.Equal(["User", "Machine"], Names<Scope>());
        Assert.Equal(["X86", "X64", "Arm64", "Neutral"], Names<Architecture>());
        Assert.Equal(["NonElevated", "Elevated"], Names<Elevation>());
        Assert.Equal(["Allow", "Deny"], Names<Outcome>());
        Assert.Equal(["Append", "Replace"], Names<InstallerArgumentsMode>());
    }

    // oracle: contract policies/CONTRACT.policy.md §text-comparison, "values from a closed set this contract defines, such as Allow or Winget, match only with their exact characters".
    [Theory]
    [InlineData("Winget", true)]
    [InlineData("winget", false)]
    [InlineData("WINGET", false)]
    [InlineData("Winget ", false)]
    [InlineData(" Winget", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ParsingMatchesExactCharacters(string? name, bool expected)
    {
        Assert.Equal(expected, ClosedSet.TryParse(name, out Manager _));
    }

    private static string[] Names<T>()
        where T : struct, Enum
        => [.. Enum.GetValues<T>().Select(ClosedSet.NameOf)];
}