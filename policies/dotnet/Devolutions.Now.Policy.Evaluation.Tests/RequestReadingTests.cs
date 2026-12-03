using System.Globalization;

using Xunit;

using static Devolutions.Now.Policy.Evaluation.Tests.RequestFixtures;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>How requests are read: the spellings, values and combinations that make a request unreadable, and what each manager reads from it.</summary>
/// <remarks>The shared suite checks each rule with one request; these cases check the rule with other spellings of the input.</remarks>
public sealed class RequestReadingTests
{
    private static readonly Dictionary<string, PackageRequest> UnreadableRequestsByCharactersRows = new()
    {
        { "custom parameter with line feed", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/a\nb"]) }) },
        { "custom parameter with carriage return", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/a\rb"]) }) },
        { "custom parameter with nul", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/a\0b"]) }) },
        { "installer arguments with line feed", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { InstallerArguments = new("/a\nb", InstallerArgumentsMode.Append) }) },
        { "installer arguments with carriage return", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { InstallerArguments = new("/a\rb", InstallerArgumentsMode.Append) }) },
        { "installer arguments with nul", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { InstallerArguments = new("/a\0b", InstallerArgumentsMode.Append) }) },
        { "source name with nul", Req("Uninstall", "Dotnet", "nuget\0org", "dotnet-ef") },
        { "source name with line feed", Req("Uninstall", "Dotnet", "nuget\norg", "dotnet-ef") },
        { "source name with carriage return", Req("Uninstall", "Dotnet", "nuget\rorg", "dotnet-ef") },
        { "winget id with percent", Req("Uninstall", "Winget", "winget", "Contoso%Tool") },
        { "winget id starting with dash", Req("Uninstall", "Winget", "winget", "-Contoso") },
        { "dotnet id starting with dash", Req("Install", "Dotnet", "nuget.org", "-dotnet-ef", "8.0.0") },
        { "winget location with percent", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\%x") }) },
        { "winget installer arguments with pipe", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { InstallerArguments = new("/a|b", InstallerArgumentsMode.Append) }) },
        { "winget installer arguments with pipe on uninstall", Req("Uninstall", "Winget", "winget", "Contoso.Tool", optIns: new RequestOptIns { InstallerArguments = new("/a|b", InstallerArgumentsMode.Append) }) },
        { "winget source name with wide space", Req("Install", "Winget", "my\u3000source", "Contoso.Tool") },
        { "winget non ascii source name", Req("Uninstall", "Winget", "D\u00E9p\u00F4t", "Contoso.Tool") },
        { "winget source name starting with underscore", Req("Uninstall", "Winget", "_source", "Contoso.Tool") },
    };

    public static TheoryData<string> UnreadableRequestsByCharactersCases => RequestFixtures.Labels(UnreadableRequestsByCharactersRows);

    // oracle: contract policies/CONTRACT.policy.md §reading
    // oracle: contract policies/CONTRACT.policy.md §manager-winget
    [Theory]
    [MemberData(nameof(UnreadableRequestsByCharactersCases))]
    public void UnreadableRequestsByCharacters(string label)
    {
        PackageRequest request = UnreadableRequestsByCharactersRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> SourceNamesThatLookLikeAnotherAreUnreadableRows = new()
    {
        { "leading space", Req("Uninstall", "Dotnet", " nuget", "dotnet-ef") },
        { "trailing tab", Req("Uninstall", "Dotnet", "nuget\t", "dotnet-ef") },
        { "trailing no break space", Req("Uninstall", "Dotnet", "nuget\u00A0", "dotnet-ef") },
        { "leading ideographic space", Req("Uninstall", "Dotnet", "\u3000nuget", "dotnet-ef") },
        { "trailing next line", Req("Uninstall", "Dotnet", "nuget\u0085", "dotnet-ef") },
        { "zero width space", Req("Uninstall", "Dotnet", "nu\u200Bget", "dotnet-ef") },
        { "soft hyphen", Req("Uninstall", "Dotnet", "nu\u00ADget", "dotnet-ef") },
        { "mongolian vowel separator", Req("Uninstall", "Dotnet", "nu\u180Eget", "dotnet-ef") },
        { "variation selector", Req("Uninstall", "Dotnet", "nuget\uFE0F", "dotnet-ef") },
        { "tag character", Req("Uninstall", "Dotnet", "nu\U000E0041get", "dotnet-ef") },
    };

    public static TheoryData<string> SourceNamesThatLookLikeAnotherAreUnreadableCases => RequestFixtures.Labels(SourceNamesThatLookLikeAnotherAreUnreadableRows);

    // oracle: contract policies/CONTRACT.policy.md §reading
    // oracle: spec Unicode 16.0.0 PropList.txt White_Space
    // oracle: spec Unicode 16.0.0 DerivedCoreProperties.txt Default_Ignorable_Code_Point
    [Theory]
    [MemberData(nameof(SourceNamesThatLookLikeAnotherAreUnreadableCases))]
    public void SourceNamesThatLookLikeAnotherAreUnreadable(string label)
    {
        PackageRequest request = SourceNamesThatLookLikeAnotherAreUnreadableRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> DistinctSourceNamesAreReadableRows = new()
    {
        { "inner space", Req("Uninstall", "Dotnet", "my source", "dotnet-ef") },
        { "inner ideographic space", Req("Uninstall", "Dotnet", "my\u3000source", "dotnet-ef") },
        { "non ascii", Req("Uninstall", "Dotnet", "D\u00E9p\u00F4t", "dotnet-ef") },
        { "length 128", Req("Uninstall", "Dotnet", new string('s', 128), "dotnet-ef") },
    };

    public static TheoryData<string> DistinctSourceNamesAreReadableCases => RequestFixtures.Labels(DistinctSourceNamesAreReadableRows);

    // oracle: contract policies/CONTRACT.policy.md §reading
    [Theory]
    [MemberData(nameof(DistinctSourceNamesAreReadableCases))]
    public void DistinctSourceNamesAreReadable(string label)
    {
        PackageRequest request = DistinctSourceNamesAreReadableRows[label];

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> UnreadableRequestsThroughManagersRows = new()
    {
        { "apt", Req("Install", "Apt", "main", "git", "1.0") },
        { "dnf", Req("Install", "Dnf", "fedora", "git", "1.0") },
        { "flatpak", Req("Install", "Flatpak", "flathub", "org.gimp.GIMP", "1.0") },
        { "homebrew", Req("Install", "Homebrew", "homebrew/core", "git", "1.0") },
        { "pacman", Req("Install", "Pacman", "core", "git", "1.0") },
        { "snap", Req("Install", "Snap", "snapcraft", "git", "1.0") },
        { "custom parameters through chocolatey", Req("Install", "Chocolatey", "chocolatey", "git", "1.0", elevated: true, optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "custom parameters through powershell", Req("Install", "PowerShell", "PSGallery", "Pester", "1.0", optIns: new RequestOptIns { CustomParameters = new(["-Force"]) }) },
        { "custom parameters through npm", Req("Install", "Npm", "npm", "react", "1.0.0", optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "custom parameters through cargo", Req("Install", "Cargo", "crates.io", "serde", "1.0.0", optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "custom parameters through pip", Req("Install", "Pip", "pip", "requests", "2.31", optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "custom parameters through dotnet", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "custom parameters through vcpkg", Req("Install", "Vcpkg", "x64-windows", "zlib", optIns: new RequestOptIns { CustomParameters = new(["--force"]) }) },
        { "installer arguments through scoop", Req("Install", "Scoop", "main", "git", optIns: new RequestOptIns { InstallerArguments = new("/q", InstallerArgumentsMode.Append) }) },
        { "installer arguments through chocolatey", Req("Install", "Chocolatey", "chocolatey", "git", "1.0", elevated: true, optIns: new RequestOptIns { InstallerArguments = new("/q", InstallerArgumentsMode.Append) }) },
        { "installer arguments through powershell", Req("Install", "PowerShell", "PSGallery", "Pester", "1.0", optIns: new RequestOptIns { InstallerArguments = new("/q", InstallerArgumentsMode.Append) }) },
        { "version through scoop", Req("Install", "Scoop", "main", "git", "1.0") },
        { "version through vcpkg", Req("Install", "Vcpkg", "x64-windows", "zlib", "1.0") },
        { "other npm source", Req("Install", "Npm", "registry", "react", "1.0.0") },
        { "other bun source", Req("Install", "Bun", "npm", "react", "1.0.0") },
        { "other cargo source", Req("Install", "Cargo", "crates", "serde", "1.0.0") },
        { "other pip source", Req("Install", "Pip", "pypi", "requests", "1.0") },
        { "other dotnet source on install", Req("Install", "Dotnet", "nuget", "dotnet-ef", "8.0.0") },
        { "npm source with non ascii case", Req("Install", "Npm", "\u1E3Fpm", "react", "1.0.0") },
        { "powershell wildcard source", Req("Install", "PowerShell", "PS*Gallery", "Pester", "1.0") },
        { "powershell source starting with dot", Req("Install", "PowerShell", ".PSGallery", "Pester", "1.0") },
        { "powershell7 source with bang", Req("Install", "PowerShell7", "PSGallery!", "Pester", "1.0") },
        { "powershell non ascii source", Req("Install", "PowerShell", "D\u00E9p\u00F4t", "Pester", "1.0") },
        { "powershell version range", Req("Install", "PowerShell", "PSGallery", "Pester", "[5.0,6.0)") },
        { "powershell id with bracket", Req("Install", "PowerShell", "PSGallery", "Pester[1]", "5.0") },
        { "chocolatey install with other source characters", Req("Install", "Chocolatey", "choco!", "git", "2.4", elevated: true) },
        { "bun version that is not semantic", Req("Install", "Bun", "Bun", "react", "18.2") },
        { "bun version with leading zero", Req("Install", "Bun", "Bun", "react", "18.02.0") },
        { "bun alias is not an identifier", Req("Install", "Bun", "Bun", "my-react:react", "18.2.0") },
        { "npm identifier outside the registry", Req("Install", "Npm", "npm", "github:user/repo", "1.0.0") },
        { "npm version with caret", Req("Install", "Npm", "npm", "react", "^18.2.0") },
    };

    public static TheoryData<string> UnreadableRequestsThroughManagersCases => RequestFixtures.Labels(UnreadableRequestsThroughManagersRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(UnreadableRequestsThroughManagersCases))]
    public void UnreadableRequestsThroughManagers(string label)
    {
        PackageRequest request = UnreadableRequestsThroughManagersRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> ReadableRequestsThroughManagersRows = new()
    {
        { "npm source in ascii upper case", Req("Install", "Npm", "NPM", "react", "1.0.0") },
        { "bun source in lower case", Req("Install", "Bun", "bun", "react", "1.0.0") },
        { "cargo source in mixed case", Req("Install", "Cargo", "Crates.IO", "serde", "1.0.0") },
        { "pip source in upper case", Req("Install", "Pip", "PIP", "requests", "2.31") },
        { "dotnet source in upper case", Req("Install", "Dotnet", "NuGet.org", "dotnet-ef", "8.0.0") },
        { "npm channel like version", Req("Install", "Npm", "npm", "react", "1.0.0-next.1") },
        { "powershell source with space dot dash underscore", Req("Install", "PowerShell", "My Repo_1.2-x", "Pester", "5.0") },
        { "scoop custom parameters", Req("Install", "Scoop", "main", "git", optIns: new RequestOptIns { CustomParameters = new(["--verbose"]) }) },
        { "chocolatey uninstall with any source", Req("Uninstall", "Chocolatey", "any source!", "git", elevated: true) },
        { "bun semantic version", Req("Install", "Bun", "Bun", "react", "18.2.0-rc.1+build.5") },
    };

    public static TheoryData<string> ReadableRequestsThroughManagersCases => RequestFixtures.Labels(ReadableRequestsThroughManagersRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(ReadableRequestsThroughManagersCases))]
    public void ReadableRequestsThroughManagers(string label)
    {
        PackageRequest request = ReadableRequestsThroughManagersRows[label];

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> UnreadableRequestsThroughScoopRows = new()
    {
        { "install location", Req("Install", "Scoop", "main", "git", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps") }) },
        { "id ending with dot", Req("Install", "Scoop", "main", "git.") },
        { "bucket with json id", Req("Install", "Scoop", "main", "git.json") },
        { "manifest url in another case", Req("Install", "Scoop", "https://example.test/git.json", "HTTPS://example.test/git.json") },
        { "parameter that is not an option", Req("Install", "Scoop", "main", "git", optIns: new RequestOptIns { CustomParameters = new(["value"]) }) },
        { "parameter with space", Req("Install", "Scoop", "main", "git", optIns: new RequestOptIns { CustomParameters = new(["--x=a b"]) }) },
    };

    public static TheoryData<string> UnreadableRequestsThroughScoopCases => RequestFixtures.Labels(UnreadableRequestsThroughScoopRows);

    // oracle: contract policies/CONTRACT.policy.md §manager-scoop
    [Theory]
    [MemberData(nameof(UnreadableRequestsThroughScoopCases))]
    public void UnreadableRequestsThroughScoop(string label)
    {
        PackageRequest request = UnreadableRequestsThroughScoopRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> ManifestUrlsWithAnotherSpellingAreUnreadableRows = new()
    {
        { "percent encoded character", Req("Install", "Scoop", "https://example.test/a%20b.json", "https://example.test/a%20b.json") },
        { "percent in the host", Req("Install", "Scoop", "https://exa%6dple.test/git.json", "https://exa%6dple.test/git.json") },
        { "fragment", Req("Install", "Scoop", "https://example.test/git.json#frag", "https://example.test/git.json#frag") },
        { "empty fragment", Req("Install", "Scoop", "https://example.test/git.json#", "https://example.test/git.json#") },
        { "port", Req("Install", "Scoop", "https://example.test:8080/git.json", "https://example.test:8080/git.json") },
        { "port in upper case scheme", Req("Install", "Scoop", "HTTPS://example.test:8080/git.json", "HTTPS://example.test:8080/git.json") },
        { "empty port", Req("Install", "Scoop", "http://example.test:/git.json", "http://example.test:/git.json") },
        { "empty host", Req("Install", "Scoop", "https:///git.json", "https:///git.json") },
        { "empty host without path", Req("Install", "Scoop", "HTTPS://", "HTTPS://") },
        { "ipv4 host", Req("Install", "Scoop", "https://192.168.0.1/git.json", "https://192.168.0.1/git.json") },
        { "ipv4 host in upper case scheme", Req("Install", "Scoop", "HTTPS://192.168.0.1/git.json", "HTTPS://192.168.0.1/git.json") },
        { "ipv4 host without path", Req("Install", "Scoop", "http://10.0.0.1", "http://10.0.0.1") },
        { "decimal host", Req("Install", "Scoop", "https://3232235777/git.json", "https://3232235777/git.json") },
        { "final label starting with a digit", Req("Install", "Scoop", "https://example.1com/git.json", "https://example.1com/git.json") },
        { "hexadecimal host", Req("Install", "Scoop", "https://0x7f.0x0.0x0.0x1/git.json", "https://0x7f.0x0.0x0.0x1/git.json") },
        { "host ending with a dot", Req("Install", "Scoop", "https://example.test./git.json", "https://example.test./git.json") },
        { "host ending with a dot without path", Req("Install", "Scoop", "http://example.test.", "http://example.test.") },
        { "dot segment", Req("Install", "Scoop", "https://example.test/./git.json", "https://example.test/./git.json") },
        { "dot dot segment", Req("Install", "Scoop", "https://example.test/a/../git.json", "https://example.test/a/../git.json") },
        { "last segment is a dot", Req("Install", "Scoop", "https://example.test/git.json/.", "https://example.test/git.json/.") },
        { "last segment is dot dot", Req("Install", "Scoop", "https://example.test/..", "https://example.test/..") },
        { "empty segment before a dot segment", Req("Install", "Scoop", "https://example.test//./git.json", "https://example.test//./git.json") },
    };

    public static TheoryData<string> ManifestUrlsWithAnotherSpellingAreUnreadableCases => RequestFixtures.Labels(ManifestUrlsWithAnotherSpellingAreUnreadableRows);

    // oracle: contract policies/CONTRACT.policy.md §manager-scoop
    [Theory]
    [MemberData(nameof(ManifestUrlsWithAnotherSpellingAreUnreadableCases))]
    public void ManifestUrlsWithAnotherSpellingAreUnreadable(string label)
    {
        PackageRequest request = ManifestUrlsWithAnotherSpellingAreUnreadableRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> ManifestUrlsWithoutAnotherSpellingAreReadableRows = new()
    {
        { "colon in the path", Req("Install", "Scoop", "https://example.test/a:b.json", "https://example.test/a:b.json") },
        { "colon in a later segment", Req("Install", "Scoop", "https://example.test/dir/c:/git.json", "https://example.test/dir/c:/git.json") },
        { "scheme in upper case", Req("Install", "Scoop", "HTTP://example.test/git.json", "HTTP://example.test/git.json") },
        { "dots in the host", Req("Install", "Scoop", "https://sub.example.test/git.json", "https://sub.example.test/git.json") },
        { "digit inside a non final label", Req("Install", "Scoop", "https://1.example.test/git.json", "https://1.example.test/git.json") },
        { "digit inside a label", Req("Install", "Scoop", "https://exam1ple.test/git.json", "https://exam1ple.test/git.json") },
        { "final label ending with a digit", Req("Install", "Scoop", "https://example.t3st/git.json", "https://example.t3st/git.json") },
        { "numeric text after the host", Req("Install", "Scoop", "https://example.test/1/git.json", "https://example.test/1/git.json") },
        { "segment starting with a dot", Req("Install", "Scoop", "https://example.test/.x/git.json", "https://example.test/.x/git.json") },
        { "dots inside a segment", Req("Install", "Scoop", "https://example.test/x..y/git.json", "https://example.test/x..y/git.json") },
        { "segment of three dots", Req("Install", "Scoop", "https://example.test/.../git.json", "https://example.test/.../git.json") },
        { "segment ending with a dot", Req("Install", "Scoop", "https://example.test/a./git.json", "https://example.test/a./git.json") },
    };

    public static TheoryData<string> ManifestUrlsWithoutAnotherSpellingAreReadableCases => RequestFixtures.Labels(ManifestUrlsWithoutAnotherSpellingAreReadableRows);

    // oracle: contract policies/CONTRACT.policy.md §manager-scoop
    [Theory]
    [MemberData(nameof(ManifestUrlsWithoutAnotherSpellingAreReadableCases))]
    public void ManifestUrlsWithoutAnotherSpellingAreReadable(string label)
    {
        PackageRequest request = ManifestUrlsWithoutAnotherSpellingAreReadableRows[label];

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> UnreadableRequestsThroughAManagerThatCannotCarryThemRows = new()
    {
        { "vcpkg architecture", Req("Install", "Vcpkg", "x64-windows", "zlib", architecture: "X64") },
        { "vcpkg source that is not a triplet", Req("Install", "Vcpkg", "x64 windows", "zlib") },
        { "vcpkg id with triplet in other case", Req("Install", "Vcpkg", "x64-windows", "zlib:X64-windows") },
        { "npm elevated", Req("Install", "Npm", "npm", "react", "1.0.0", elevated: true) },
        { "npm skip hash check", Req("Install", "Npm", "npm", "react", "1.0.0", optIns: new RequestOptIns { SkipHashCheck = true }) },
        { "npm install location", Req("Install", "Npm", "npm", "react", "1.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps") }) },
        { "npm architecture", Req("Install", "Npm", "npm", "react", "1.0.0", architecture: "X64") },
        { "npm id with percent", Req("Install", "Npm", "npm", "re%act", "1.0.0") },
        { "cargo elevated", Req("Install", "Cargo", "crates.io", "serde", "1.0.0", elevated: true) },
        { "cargo pre post commands", Req("Install", "Cargo", "crates.io", "serde", "1.0.0", optIns: new RequestOptIns { PrePostCommands = new("x", null) }) },
        { "cargo kill before operation", Req("Install", "Cargo", "crates.io", "serde", "1.0.0", optIns: new RequestOptIns { KillBeforeOperation = new(["a.exe"]) }) },
        { "cargo location with batch character", Req("Install", "Cargo", "crates.io", "serde", "1.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\%x") }) },
        { "cargo uninstall with version", Req("Uninstall", "Cargo", "crates.io", "serde", "1.0.0") },
        { "cargo id with dot", Req("Install", "Cargo", "crates.io", "serde.json", "1.0.0") },
        { "pip id ending with dash", Req("Install", "Pip", "pip", "requests-", "2.31") },
        { "pip uninstall with version", Req("Uninstall", "Pip", "pip", "requests", "2.31") },
        { "dotnet machine scope", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", scope: "Machine", elevated: true) },
        { "dotnet uninstall with architecture", Req("Uninstall", "Dotnet", "nuget.org", "dotnet-ef", architecture: "X64") },
        { "chocolatey user scope", Req("Install", "Chocolatey", "chocolatey", "git", "2.4", scope: "User", elevated: true) },
        { "chocolatey arm64", Req("Install", "Chocolatey", "chocolatey", "git", "2.4", architecture: "Arm64", elevated: true) },
        { "chocolatey install location", Req("Install", "Chocolatey", "chocolatey", "git", "2.4", elevated: true, optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps") }) },
        { "chocolatey id ending with nupkg", Req("Install", "Chocolatey", "chocolatey", "git.NUPKG", "2.4", elevated: true) },
        { "chocolatey id all", Req("Install", "Chocolatey", "chocolatey", "ALL", "2.4", elevated: true) },
    };

    public static TheoryData<string> UnreadableRequestsThroughAManagerThatCannotCarryThemCases => RequestFixtures.Labels(UnreadableRequestsThroughAManagerThatCannotCarryThemRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(UnreadableRequestsThroughAManagerThatCannotCarryThemCases))]
    public void UnreadableRequestsThroughAManagerThatCannotCarryThem(string label)
    {
        PackageRequest request = UnreadableRequestsThroughAManagerThatCannotCarryThemRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, (PackageRequest, OptIn[])> WingetOptInsAreUsedWhenPresentRows = new()
    {
        { "custom parameter", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/quiet"]) }), [OptIn.CustomParameters]) },
        { "pre operation command", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { PrePostCommands = new("cmd", null) }), [OptIn.PrePostCommands]) },
        { "post operation command", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { PrePostCommands = new(null, "cmd") }), [OptIn.PrePostCommands]) },
        { "every opt in in table order", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { Interactive = true, SkipHashCheck = true, CustomInstallLocation = new("C:\\Apps"), CustomParameters = new(["/quiet"]), InstallerArguments = new("/quiet", InstallerArgumentsMode.Append), PrePostCommands = new("cmd", null), KillBeforeOperation = new(["tool.exe"]), UninstallPrevious = true, NoUpgrade = true }), [OptIn.Interactive, OptIn.SkipHashCheck, OptIn.CustomInstallLocation, OptIn.CustomParameters, OptIn.InstallerArguments, OptIn.PrePostCommands, OptIn.KillBeforeOperation, OptIn.UninstallPrevious, OptIn.NoUpgrade]) },
    };

    public static TheoryData<string> WingetOptInsAreUsedWhenPresentCases => RequestFixtures.Labels(WingetOptInsAreUsedWhenPresentRows);

    // oracle: contract policies/CONTRACT.policy.md §opt-ins
    [Theory]
    [MemberData(nameof(WingetOptInsAreUsedWhenPresentCases))]
    public void WingetOptInsAreUsedWhenPresent(string label)
    {
        (PackageRequest request, OptIn[] expected) = WingetOptInsAreUsedWhenPresentRows[label];

        Assert.Equal(expected, OptInsUsedBy(request));
    }

    private static readonly Dictionary<string, PackageRequest> WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadableRows = new()
    {
        { "long option ignoring ascii case with equals", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--LOCATION=C:\\Apps"]) }) },
        { "short option sharing its element", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-il", "C:\\Apps"]) }) },
        { "long option name ends at equals", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--interactive=false"]) }) },
        { "custom with equals", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--custom=/quiet"]) }) },
        { "force", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/quiet", "--force"]) }) },
        { "uninstall previous", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--uninstall-previous"]) }) },
        { "manifest", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--manifest=app.yaml"]) }) },
        { "short manifest", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-m", "app.yaml"]) }) },
    };

    public static TheoryData<string> WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadableCases => RequestFixtures.Labels(WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadableRows);

    // oracle: contract policies/CONTRACT.policy.md §manager-winget
    [Theory]
    [MemberData(nameof(WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadableCases))]
    public void WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadable(string label)
    {
        PackageRequest request = WingetCustomParametersAskingForAnotherOptInOrSourceAreUnreadableRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, PackageRequest> WingetCustomParametersThatAskForNothingElseAreCustomParametersOnlyRows = new()
    {
        { "plain parameter", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["/quiet"]) }) },
        { "short options end at equals", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-e=i"]) }) },
        { "lone dash is not an option", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-", "x"]) }) },
        { "value of an option is not an option", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--architecture", "--interactive"]) }) },
        { "value of an option after equals is not an option", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--architecture=--force"]) }) },
    };

    public static TheoryData<string> WingetCustomParametersThatAskForNothingElseAreCustomParametersOnlyCases => RequestFixtures.Labels(WingetCustomParametersThatAskForNothingElseAreCustomParametersOnlyRows);

    // oracle: contract policies/CONTRACT.policy.md §manager-winget
    [Theory]
    [MemberData(nameof(WingetCustomParametersThatAskForNothingElseAreCustomParametersOnlyCases))]
    public void WingetCustomParametersThatAskForNothingElseAreCustomParametersOnly(string label)
    {
        PackageRequest request = WingetCustomParametersThatAskForNothingElseAreCustomParametersOnlyRows[label];

        Assert.Equal([OptIn.CustomParameters], OptInsUsedBy(request));
    }

    private static readonly Dictionary<string, (PackageRequest, OptIn[])> OptInsTheCommandDoesNotCarryAreStillUsedRows = new()
    {
        { "interactive under powershell", (Req("Install", "PowerShell", "PSGallery", "Pester", "5.0", optIns: new RequestOptIns { Interactive = true }), [OptIn.Interactive]) },
        { "install location under powershell", (Req("Install", "PowerShell", "PSGallery", "Pester", "5.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps") }), [OptIn.CustomInstallLocation]) },
        { "installer arguments on a winget uninstall", (Req("Uninstall", "Winget", "winget", "Contoso.Tool", optIns: new RequestOptIns { InstallerArguments = new("/quiet", InstallerArgumentsMode.Append) }), [OptIn.InstallerArguments]) },
    };

    public static TheoryData<string> OptInsTheCommandDoesNotCarryAreStillUsedCases => RequestFixtures.Labels(OptInsTheCommandDoesNotCarryAreStillUsedRows);

    // oracle: contract policies/CONTRACT.policy.md §reading
    // oracle: contract policies/CONTRACT.policy.md §manager-winget
    [Theory]
    [MemberData(nameof(OptInsTheCommandDoesNotCarryAreStillUsedCases))]
    public void OptInsTheCommandDoesNotCarryAreStillUsed(string label)
    {
        (PackageRequest request, OptIn[] expected) = OptInsTheCommandDoesNotCarryAreStillUsedRows[label];

        Assert.Equal(expected, OptInsUsedBy(request));
    }

    private static readonly Dictionary<string, PackageRequest> PlainLocalPathsPassRows = new()
    {
        { "drive root", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\") }) },
        { "drive root with slash", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("c:/") }) },
        { "directory", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Program Files\\Contoso") }) },
        { "forward slashes and repeated separators", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("d://apps//tool/") }) },
        { "inner dot and space", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\a.b c\\x") }) },
    };

    public static TheoryData<string> PlainLocalPathsPassCases => RequestFixtures.Labels(PlainLocalPathsPassRows);

    // oracle: contract policies/CONTRACT.policy.md §install-location
    [Theory]
    [MemberData(nameof(PlainLocalPathsPassCases))]
    public void PlainLocalPathsPass(string label)
    {
        PackageRequest request = PlainLocalPathsPassRows[label];

        Assert.Equal(Check.AllowRules, CheckOf(GrantLocations, request));
    }

    private static readonly Dictionary<string, PackageRequest> OtherInstallLocationsFailRows = new()
    {
        { "drive without separator", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:") }) },
        { "drive relative", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:Apps") }) },
        { "relative", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("Apps\\Tool") }) },
        { "rooted without drive", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("\\Apps") }) },
        { "unc", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("\\\\server\\share\\Apps") }) },
        { "device path", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("\\\\?\\C:\\Apps") }) },
        { "digit drive", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("1:\\Apps") }) },
        { "non ascii drive", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("\u00C9:\\Apps") }) },
        { "dot segment", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\.\\Tool") }) },
        { "dot dot segment", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\..\\Windows") }) },
        { "segment ending with dot", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps.") }) },
        { "segment ending with space", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps \\Tool") }) },
        { "segment starting with space", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\ Apps") }) },
        { "colon in segment", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\a:b") }) },
        { "alternate data stream", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\tool.exe:stream") }) },
        { "wildcard", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\*") }) },
        { "question mark", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\?") }) },
        { "quote", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\\"x\"") }) },
        { "angle bracket", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\<x") }) },
        { "pipe", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\a|b") }) },
        { "c0 control", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\a\u0001b") }) },
        { "delete control", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\a\u007Fb") }) },
        { "c1 control", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", optIns: new RequestOptIns { CustomInstallLocation = new("C:\\Apps\\a\u009Fb") }) },
    };

    public static TheoryData<string> OtherInstallLocationsFailCases => RequestFixtures.Labels(OtherInstallLocationsFailRows);

    // oracle: contract policies/CONTRACT.policy.md §install-location
    [Theory]
    [MemberData(nameof(OtherInstallLocationsFailCases))]
    public void OtherInstallLocationsFail(string label)
    {
        PackageRequest request = OtherInstallLocationsFailRows[label];

        Assert.Equal(Check.InstallLocation, CheckOf(GrantLocations, request));
    }

    private static readonly Dictionary<string, (PackageRequest, Check)> MissingVersionsRows = new()
    {
        { "dotnet identifier selects the version", (Req("Install", "Dotnet", "nuget.org", "dotnet-ef@8.0.0", "8.0.0"), Check.MissingVersion) },
        { "leading at selects no version", (Req("Install", "Winget", "winget", "@Contoso", "1.2.3"), Check.AllowRules) },
        { "short version option without value", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-v"]) }), Check.MissingVersion) },
        { "version option takes an option as its value", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--version", "--interactive"]) }), Check.MissingVersion) },
        { "npm two components", (Req("Install", "Npm", "npm", "react", "18.2"), Check.MissingVersion) },
        { "npm tilde range", (Req("Install", "Npm", "npm", "react", "~18.2.0"), Check.MissingVersion) },
        { "npm wildcard range", (Req("Install", "Npm", "npm", "react", "18.*"), Check.MissingVersion) },
        { "npm three components", (Req("Install", "Npm", "npm", "react", "18.2.0"), Check.AllowRules) },
        { "npm prerelease", (Req("Install", "Npm", "npm", "react", "19.0.0-rc.1"), Check.AllowRules) },
        { "bun three components", (Req("Install", "Bun", "Bun", "react", "18.2.0"), Check.AllowRules) },
        { "powershell7 range", (Req("Install", "PowerShell7", "PSGallery", "Pester", "[5.0,6.0)"), Check.MissingVersion) },
        { "powershell7 wildcard", (Req("Install", "PowerShell7", "PSGallery", "Pester", "5.*"), Check.MissingVersion) },
        { "powershell7 open range", (Req("Install", "PowerShell7", "PSGallery", "Pester", "[5.0,]"), Check.MissingVersion) },
        { "powershell7 version", (Req("Install", "PowerShell7", "PSGallery", "Pester", "5.3.3"), Check.AllowRules) },
        { "powershell7 two components", (Req("Install", "PowerShell7", "PSGallery", "Pester", "5.3"), Check.AllowRules) },
        { "powershell7 prerelease", (Req("Install", "PowerShell7", "PSGallery", "Pester", "5.4.0-rc1"), Check.AllowRules) },
        { "pip trailing dot", (Req("Install", "Pip", "pip", "requests", "2."), Check.MissingVersion) },
        { "pip empty component", (Req("Install", "Pip", "pip", "requests", "2..31"), Check.MissingVersion) },
        { "pip leading dot", (Req("Install", "Pip", "pip", "requests", ".31"), Check.MissingVersion) },
        { "npm alias suffix selects no version", (Req("Install", "Npm", "npm", "my-react:react@18.2.0", "18.2.0"), Check.AllowRules) },
        { "npm scoped name selects no version", (Req("Install", "Npm", "npm", "@contoso/ui", "1.2.3"), Check.AllowRules) },
        { "cargo one component", (Req("Install", "Cargo", "crates.io", "serde", "1"), Check.MissingVersion) },
        { "cargo three components", (Req("Install", "Cargo", "crates.io", "serde", "1.0.0"), Check.AllowRules) },
        { "dotnet two components", (Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0"), Check.MissingVersion) },
        { "dotnet four components", (Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0.1"), Check.AllowRules) },
        { "chocolatey two components", (Req("Install", "Chocolatey", "chocolatey", "git", "2.4", elevated: true), Check.AllowRules) },
        { "pip two components", (Req("Install", "Pip", "pip", "requests", "2.31"), Check.AllowRules) },
    };

    public static TheoryData<string> MissingVersionsCases => RequestFixtures.Labels(MissingVersionsRows);

    // oracle: contract policies/CONTRACT.policy.md §missing-version
    // oracle: contract policies/CONTRACT.policy.md §manager-npm
    [Theory]
    [MemberData(nameof(MissingVersionsCases))]
    public void MissingVersions(string label)
    {
        (PackageRequest request, Check expected) = MissingVersionsRows[label];

        Assert.Equal(expected, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, (PackageRequest, string)> KnownScopesRows = new()
    {
        { "winget option ignoring ascii case", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["--scope=USER"]) }), "User") },
        { "winget option after end of options", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", scope: "User", optIns: new RequestOptIns { CustomParameters = new(["--", "--scope", "machine"]) }), "User") },
        { "chocolatey field", (Req("Uninstall", "Chocolatey", "chocolatey", "git", scope: "Machine", elevated: true), "Machine") },
        { "powershell install", (Req("Install", "PowerShell", "PSGallery", "Pester", "5.0"), "User") },
        { "pip install", (Req("Install", "Pip", "pip", "requests", "2.31"), "User") },
    };

    public static TheoryData<string> KnownScopesCases => RequestFixtures.Labels(KnownScopesRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(KnownScopesCases))]
    public void KnownScopes(string label)
    {
        (PackageRequest request, string value) = KnownScopesRows[label];

        Assert.Equal(Check.AllowRules, CheckSelecting(string.Format(CultureInfo.InvariantCulture, "\"Scopes\":[\"{0}\"]", value), request));
    }

    private static readonly Dictionary<string, PackageRequest> UnknownScopesRows = new()
    {
        { "winget field and option", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", scope: "Machine", elevated: true, optIns: new RequestOptIns { CustomParameters = new(["--scope", "machine"]) }) },
        { "powershell uninstall", Req("Uninstall", "PowerShell", "PSGallery", "Pester") },
        { "powershell7 uninstall", Req("Uninstall", "PowerShell7", "PSGallery", "Pester") },
    };

    public static TheoryData<string> UnknownScopesCases => RequestFixtures.Labels(UnknownScopesRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    // oracle: contract policies/CONTRACT.policy.md §applicability
    [Theory]
    [MemberData(nameof(UnknownScopesCases))]
    public void UnknownScopes(string label)
    {
        PackageRequest request = UnknownScopesRows[label];

        Assert.Equal(Check.DefaultDeny, CheckSelecting("\"Scopes\":[\"User\",\"Machine\"]", request));
    }

    private static readonly Dictionary<string, PackageRequest> ScopeThatMayBeMachineWithoutElevationIsUnreadableRows = new()
    {
        { "machine option with user scope", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", scope: "User", optIns: new RequestOptIns { CustomParameters = new(["--scope=machine"]) }) },
        { "scope option and field", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", scope: "User", optIns: new RequestOptIns { CustomParameters = new(["--scope", "user"]) }) },
        { "chocolatey default machine", Req("Install", "Chocolatey", "chocolatey", "git", "2.4") },
    };

    public static TheoryData<string> ScopeThatMayBeMachineWithoutElevationIsUnreadableCases => RequestFixtures.Labels(ScopeThatMayBeMachineWithoutElevationIsUnreadableRows);

    // oracle: contract policies/CONTRACT.policy.md §reading
    [Theory]
    [MemberData(nameof(ScopeThatMayBeMachineWithoutElevationIsUnreadableCases))]
    public void ScopeThatMayBeMachineWithoutElevationIsUnreadable(string label)
    {
        PackageRequest request = ScopeThatMayBeMachineWithoutElevationIsUnreadableRows[label];

        Assert.Equal(Check.UnreadableRequest, CheckOf(GrantAll, request));
    }

    private static readonly Dictionary<string, (PackageRequest, string)> KnownArchitecturesRows = new()
    {
        { "winget option", (Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", optIns: new RequestOptIns { CustomParameters = new(["-a", "X86"]) }), "X86") },
        { "vcpkg triplet ignoring ascii case", (Req("Install", "Vcpkg", "ARM64-Linux", "zlib"), "Arm64") },
        { "vcpkg update triplet", (Req("Update", "Vcpkg", "x86-windows", "zlib"), "X86") },
        { "vcpkg uninstall triplet", (Req("Uninstall", "Vcpkg", "arm64-windows", "zlib"), "Arm64") },
        { "npm default", (Req("Install", "Npm", "npm", "react", "18.2.0"), "Neutral") },
        { "bun default", (Req("Install", "Bun", "Bun", "react", "18.2.0"), "Neutral") },
        { "cargo default", (Req("Install", "Cargo", "crates.io", "serde", "1.0.0"), "Neutral") },
        { "pip default", (Req("Install", "Pip", "pip", "requests", "2.31"), "Neutral") },
        { "dotnet field", (Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", architecture: "X64"), "X64") },
        { "chocolatey field", (Req("Install", "Chocolatey", "chocolatey", "git", "2.4", architecture: "X86", elevated: true), "X86") },
        { "powershell whatever the field", (Req("Install", "PowerShell", "PSGallery", "Pester", "5.0", architecture: "X64"), "Neutral") },
    };

    public static TheoryData<string> KnownArchitecturesCases => RequestFixtures.Labels(KnownArchitecturesRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    [Theory]
    [MemberData(nameof(KnownArchitecturesCases))]
    public void KnownArchitectures(string label)
    {
        (PackageRequest request, string value) = KnownArchitecturesRows[label];

        Assert.Equal(Check.AllowRules, CheckSelecting(string.Format(CultureInfo.InvariantCulture, "\"Architectures\":[\"{0}\"]", value), request));
    }

    private static readonly Dictionary<string, PackageRequest> UnknownArchitecturesRows = new()
    {
        { "winget field and option", Req("Install", "Winget", "winget", "Contoso.Tool", "1.2.3", architecture: "X64", optIns: new RequestOptIns { CustomParameters = new(["--architecture", "x64"]) }) },
        { "vcpkg other triplet", Req("Install", "Vcpkg", "wasm32-emscripten", "zlib") },
        { "vcpkg update other triplet", Req("Update", "Vcpkg", "wasm32-emscripten", "zlib") },
        { "vcpkg uninstall other triplet", Req("Uninstall", "Vcpkg", "wasm32-emscripten", "zlib") },
        { "dotnet neutral", Req("Install", "Dotnet", "nuget.org", "dotnet-ef", "8.0.0", architecture: "Neutral") },
        { "chocolatey x64", Req("Install", "Chocolatey", "chocolatey", "git", "2.4", architecture: "X64", elevated: true) },
        { "chocolatey without architecture", Req("Install", "Chocolatey", "chocolatey", "git", "2.4", elevated: true) },
    };

    public static TheoryData<string> UnknownArchitecturesCases => RequestFixtures.Labels(UnknownArchitecturesRows);

    // oracle: contract policies/CONTRACT.policy.md §managers
    // oracle: contract policies/CONTRACT.policy.md §applicability
    [Theory]
    [MemberData(nameof(UnknownArchitecturesCases))]
    public void UnknownArchitectures(string label)
    {
        PackageRequest request = UnknownArchitecturesRows[label];

        Assert.Equal(Check.DefaultDeny, CheckSelecting("\"Architectures\":[\"X86\",\"X64\",\"Arm64\",\"Neutral\"]", request));
    }

    // oracle: contract policies/CONTRACT.policy.md §managers
    // oracle: contract policies/CONTRACT.policy.md §source-selector
    [Theory]
    [InlineData("Scoop", "main", "git", null)]
    [InlineData("Vcpkg", "x64-windows", "zlib", null)]
    [InlineData("PowerShell", "PSGallery", "Pester", "5.0.0")]
    [InlineData("PowerShell7", "PSGallery", "Pester", "5.0.0")]
    public void SourceOfAnUpdateIsTheNameItCarries(string manager, string source, string id, string? version)
    {
        PackageRequest request = Req("Update", manager, source, id, version);

        Check Selecting(string name)
            => CheckSelecting($"\"Operations\":[\"Update\"],\"Sources\":[{{\"Manager\":\"{manager}\",\"Source\":\"{name}\"}}]", request);

        Assert.Equal([Check.AllowRules, Check.DefaultDeny], [Selecting(source), Selecting("elsewhere")]);
    }

    // oracle: contract policies/CONTRACT.wire.md §package-request
    [Fact]
    public void PackageIdOf256AllowedCharactersIsReadable()
    {
        const string Characters = "aZ09._+/:[],#$%{}-";
        string id = string.Concat(Enumerable.Repeat(Characters, (256 / Characters.Length) + 1))[..256];

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, Req("Install", "Dotnet", "nuget.org", id, "8.0.0")));
    }

    // oracle: contract policies/CONTRACT.wire.md §package-request
    [Fact]
    public void InputBoundsAtTheirMaximumAreReadable()
    {
        PackageRequest request = Req(
            "Install",
            "Winget",
            new string('s', 128),
            "Contoso.Tool",
            new string('1', 128),
            optIns: new RequestOptIns
            {
                CustomInstallLocation = new("C:\\" + new string('a', 2045)),
                CustomParameters = new([.. Enumerable.Repeat(new string('p', 512), 64)]),
                InstallerArguments = new(new string('a', 2048), InstallerArgumentsMode.Append),
                PrePostCommands = new(new string('c', 2048), "c"),
                KillBeforeOperation = new([.. Enumerable.Repeat(new string('k', 128), 64)]),
            });

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, request));
    }

    // oracle: contract policies/CONTRACT.policy.md §reading
    // oracle: contract policies/CONTRACT.policy.md §install-location
    [Fact]
    public void InstallLocationTheCommandDoesNotCarryIsChecked()
    {
        PackageRequest request = Req("Install", "PowerShell", "PSGallery", "Pester", "5.0", optIns: new RequestOptIns { CustomInstallLocation = new("Apps") });

        Assert.Equal(Check.InstallLocation, CheckOf(GrantAll, request));
    }

    // oracle: contract policies/CONTRACT.policy.md §install-location
    [Fact]
    public void InstallLocationCheckReadsOnlyTheInstallLocation()
    {
        PackageRequest request = WingetInstall(new RequestOptIns
        {
            CustomParameters = new(["--scope=user"]),
            InstallerArguments = new("Apps", InstallerArgumentsMode.Append),
            CustomInstallLocation = new("C:\\Apps"),
        });

        Assert.Equal(Check.AllowRules, CheckOf(GrantAll, request));
    }

    // oracle: contract policies/CONTRACT.policy.md §manager-chocolatey
    // oracle: contract policies/CONTRACT.policy.md §reading
    [Fact]
    public void ChocolateyDefaultMachineScopeNeedsElevationAndIsMachine()
    {
        PackageRequest request = Req("Install", "Chocolatey", "chocolatey", "git", "2.4");

        Assert.Equal(
            [Check.UnreadableRequest, Check.AllowRules],
            [
                CheckSelecting("\"Scopes\":[\"Machine\"]", request),
                CheckSelecting("\"Scopes\":[\"Machine\"],\"Elevation\":\"Elevated\"", request with { Elevation = Elevation.Elevated }),
            ]);
    }
}