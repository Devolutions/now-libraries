using System.Text;

namespace Devolutions.Now.Policy.Evaluation;

/// <summary>How a manager puts a package name in canonical form (§package-identity).</summary>
internal enum CanonicalForm
{
    /// <summary>ASCII letters in lowercase.</summary>
    Lowercase,

    /// <summary>The name as written.</summary>
    Exact,

    /// <summary>ASCII letters in lowercase and <c>_</c> as <c>-</c>.</summary>
    Cargo,

    /// <summary>ASCII letters in lowercase and each run of <c>-</c>, <c>_</c> and <c>.</c> as one <c>-</c>.</summary>
    Pip,
}

/// <summary>The outcome of the install location check (§install-location).</summary>
/// <param name="Used">Whether the request uses <c>CustomInstallLocation</c>.</param>
/// <param name="Normalized">The normalized location, or null when the request fails the check or does not use the opt-in.</param>
internal readonly record struct InstallLocationCheck(bool Used, string? Normalized)
{
    internal bool Fails => Used && Normalized is null;
}

/// <summary>The properties and opt-ins of a readable request (§request-properties); a null property is unknown.</summary>
/// <param name="Operation">The operation.</param>
/// <param name="Manager">The manager.</param>
/// <param name="Source">The source name, or null when it is unknown.</param>
/// <param name="ManifestSource">Whether the source is a Scoop manifest URL or path, which compares with exact characters (§manager-scoop).</param>
/// <param name="PackageNames">The package names in their manager's canonical form.</param>
/// <param name="CanonicalForm">The canonical form of the manager.</param>
/// <param name="Version">The concrete version, or null when the version is unknown.</param>
/// <param name="MissingVersion">Whether the request is missing its version (§missing-version).</param>
/// <param name="Scope">The scope, or null when it is unknown.</param>
/// <param name="Architecture">The architecture, or null when it is unknown.</param>
/// <param name="Elevation">The elevation.</param>
/// <param name="OptIns">The opt-ins the request uses.</param>
/// <param name="CustomParameters">The custom parameters, which are the elements of <c>OptIns.CustomParameters.Values</c>.</param>
/// <param name="InstallLocation">The install location check.</param>
internal sealed record ReadRequest(
    Operation Operation,
    Manager Manager,
    string? Source,
    bool ManifestSource,
    IReadOnlyList<string> PackageNames,
    CanonicalForm CanonicalForm,
    string? Version,
    bool MissingVersion,
    Scope? Scope,
    Architecture? Architecture,
    Elevation Elevation,
    IReadOnlySet<OptIn> OptIns,
    IReadOnlyList<string> CustomParameters,
    InstallLocationCheck InstallLocation);

/// <summary>Reads a request the way the broker executes it (§reading, §managers).</summary>
/// <remarks>
/// This is the only place that knows how the broker builds commands, so a change to a command changes only this class.
/// Request text is UTF-16, and what the contract says of code points runs over runes.
/// Every search for a string is ordinal and every ASCII class and fold is explicit, because the platform's defaults differ from the contract.
/// </remarks>
internal static class RequestReader
{
    private static readonly char[] BatchCharacters = ['"', '%', '!', '^', '&', '|', '<', '>'];

    private static readonly (string Name, WingetOption Option)[] WingetLongOptions =
    [
        ("location", WingetOption.Location),
        ("scope", WingetOption.Scope),
        ("architecture", WingetOption.Architecture),
        ("interactive", WingetOption.Interactive),
        ("override", WingetOption.InstallerArguments),
        ("custom", WingetOption.InstallerArguments),
        ("ignore-security-hash", WingetOption.SkipHashCheck),
        ("force", WingetOption.SkipHashCheck),
        ("no-upgrade", WingetOption.NoUpgrade),
        ("uninstall-previous", WingetOption.UninstallPrevious),
        ("version", WingetOption.Version),
        ("source", WingetOption.Source),
        ("manifest", WingetOption.Source),
        ("dependency-source", WingetOption.Source),
        ("all", WingetOption.UpgradeAll),
        ("recurse", WingetOption.UpgradeAll),
    ];

    private enum WingetOption
    {
        /// <summary>Would ask for <c>CustomInstallLocation</c>.</summary>
        Location,
        Scope,
        Architecture,

        /// <summary>Would ask for <c>Interactive</c>.</summary>
        Interactive,

        /// <summary>Would ask for <c>InstallerArguments</c>.</summary>
        InstallerArguments,

        /// <summary>Would ask for <c>SkipHashCheck</c>.</summary>
        SkipHashCheck,

        /// <summary>Would ask for <c>NoUpgrade</c>.</summary>
        NoUpgrade,

        /// <summary>Would ask for <c>UninstallPrevious</c>.</summary>
        UninstallPrevious,
        Version,

        /// <summary>Would change the source, or the source of the package's dependencies.</summary>
        Source,

        /// <summary>Upgrades every installed package that has an update when the operation is an Update.</summary>
        UpgradeAll,
    }

    /// <summary>Reads the well-formed <paramref name="request"/>, or returns null when it is unreadable (§reading).</summary>
    internal static ReadRequest? Read(PackageRequest request)
    {
        Operation operation = request.Operation;
        Manager manager = request.Manager;
        HashSet<OptIn> used = UsedOptIns(request.OptIns);
        IReadOnlyList<string> customParameters = request.OptIns?.CustomParameters?.Values ?? [];

        if (!CommandIsBuilt(request, used, customParameters) || !VersionIsReadable(request))
        {
            return null;
        }

        ParameterEffects parameters = new();
        if (manager == Manager.Winget)
        {
            ParameterEffects? effects = ReadWingetParameters(operation, customParameters);
            if (effects is null)
            {
                return null;
            }

            parameters = effects;
        }
        else if (manager == Manager.Scoop && customParameters.Any(ScoopParameterIsRefused))
        {
            return null;
        }

        string sourceName = request.Source.Name;
        bool manifestSource = manager == Manager.Scoop && IsScoopManifest(sourceName);
        Identity identity = ReadIdentity(manager, request.Package.Id);
        CanonicalForm canonicalForm = CanonicalFormOf(manager, manifestSource);

        // No uninstall command is limited to packages installed from the source.
        string? source = operation == Operation.Uninstall ? null : sourceName;

        string? version = ConcreteVersion(manager, request.Package.Version, identity, parameters);
        bool missingVersion = operation is Operation.Install or Operation.Update
            && manager is not (Manager.Scoop or Manager.Vcpkg)
            && version is null;

        Scope? scope = ReadScope(manager, operation, request.Scope, parameters);
        Architecture? architecture = ReadArchitecture(manager, request.Package.Architecture, sourceName, parameters);

        // A request that may act machine-wide without saying so in `Scope` is unreadable when it runs non-elevated.
        bool scopeUnknownByParameter = parameters.Scopes.Count > 0 && scope is null;
        if (request.Elevation == Elevation.NonElevated && (scope == Scope.Machine || scopeUnknownByParameter))
        {
            return null;
        }

        InstallLocationCheck installLocation = request.OptIns?.CustomInstallLocation is { } location
            ? new InstallLocationCheck(true, NormalizePlainLocalPath(location.Path))
            : new InstallLocationCheck(false, null);

        return new ReadRequest(
            operation,
            manager,
            source,
            manifestSource,
            [.. identity.Names.Select(name => Canonicalize(canonicalForm, name))],
            canonicalForm,
            version,
            missingVersion,
            scope,
            architecture,
            request.Elevation,
            used,
            customParameters,
            installLocation);
    }

    /// <summary>Puts a package name or a pattern in canonical form; every form keeps <c>*</c> and changes no character across it.</summary>
    internal static string Canonicalize(CanonicalForm form, string name)
    {
        switch (form)
        {
            case CanonicalForm.Exact:
                return name;
            case CanonicalForm.Lowercase:
                return Ascii.ToLower(name);
            case CanonicalForm.Cargo:
                return Ascii.ToLower(name).Replace('_', '-');
            default:
                StringBuilder canonical = new(name.Length);
                foreach (char c in name)
                {
                    if (c is not ('-' or '_' or '.'))
                    {
                        canonical.Append(Ascii.ToLower(c));
                    }
                    else if (canonical.Length == 0 || canonical[^1] != '-')
                    {
                        // Every `-` already in the canonical form ends a run, so a run continues when the form ends with one.
                        canonical.Append('-');
                    }
                }

                return canonical.ToString();
        }
    }

    /// <summary>Returns the opt-ins a request uses, which are exactly the keys of its <c>OptIns</c> (§opt-ins).</summary>
    private static HashSet<OptIn> UsedOptIns(RequestOptIns? optIns)
    {
        HashSet<OptIn> used = [];
        if (optIns is null)
        {
            return used;
        }

        (OptIn OptIn, bool Present)[] keys =
        [
            (OptIn.Interactive, optIns.Interactive),
            (OptIn.SkipHashCheck, optIns.SkipHashCheck),
            (OptIn.CustomInstallLocation, optIns.CustomInstallLocation is not null),
            (OptIn.CustomParameters, optIns.CustomParameters is not null),
            (OptIn.InstallerArguments, optIns.InstallerArguments is not null),
            (OptIn.PrePostCommands, optIns.PrePostCommands is not null),
            (OptIn.KillBeforeOperation, optIns.KillBeforeOperation is not null),
            (OptIn.UninstallPrevious, optIns.UninstallPrevious),
            (OptIn.NoUpgrade, optIns.NoUpgrade),
        ];

        foreach ((OptIn optIn, bool present) in keys)
        {
            if (present)
            {
                used.Add(optIn);
            }
        }

        return used;
    }

    /// <summary>Returns whether the broker builds a command for <paramref name="request"/>, apart from the cases that concern its version, its Winget custom parameters and its Scoop custom parameters (§reading, §managers).</summary>
    private static bool CommandIsBuilt(PackageRequest request, HashSet<OptIn> used, IReadOnlyList<string> customParameters)
    {
        Manager manager = request.Manager;
        string id = request.Package.Id;
        string source = request.Source.Name;
        bool uninstall = request.Operation == Operation.Uninstall;
        bool elevated = request.Elevation == Elevation.Elevated;
        Architecture? architecture = request.Package.Architecture;
        bool hasConcreteArchitecture = architecture is Architecture.X86 or Architecture.X64 or Architecture.Arm64;

        string? installerArguments = request.OptIns?.InstallerArguments?.Arguments;
        string? location = request.OptIns?.CustomInstallLocation?.Path;

        // The broker cannot pass U+0000, U+000A and U+000D to a manager.
        bool sourceDistinct = !StartsWithWhiteSpace(source)
            && !EndsWithWhiteSpace(source)
            && !source.EnumerateRunes().Any(static rune => Text.IsDefaultIgnorable(rune.Value));
        bool idReadsAsAnOption = manager is Manager.Winget or Manager.Dotnet && id.StartsWith('-');

        bool common = !Unpassable(source)
            && !Unpassable(id)
            && !customParameters.Any(Unpassable)
            && !customParameters.Any(HasNonAsciiOptionName)
            && !(installerArguments is not null && Unpassable(installerArguments))
            && sourceDistinct
            && (manager is Manager.Winget or Manager.Scoop || !used.Contains(OptIn.CustomParameters))
            && (manager == Manager.Winget || !used.Contains(OptIn.InstallerArguments))
            && !idReadsAsAnOption;
        if (!common)
        {
            return false;
        }

        switch (manager)
        {
            case Manager.Winget:
                return !HasBatchCharacter(id)
                    && !(location is not null && HasBatchCharacter(location))
                    && !customParameters.Any(HasBatchCharacter)
                    && !(installerArguments is not null && HasBatchCharacter(installerArguments))
                    && IsPlainSourceName(source);

            case Manager.PowerShell or Manager.PowerShell7:
                return IsPlainSourceName(source) && !id.Contains('[') && !id.Contains(']');

            case Manager.Scoop:
                return !elevated
                    && !Refuses(used, OptIn.Interactive, OptIn.CustomInstallLocation, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && !(uninstall && used.Contains(OptIn.SkipHashCheck))
                    && !(request.Operation != Operation.Install && architecture is not null)
                    && !(request.Operation == Operation.Install && architecture == Architecture.Neutral)
                    && !id.Contains('[')
                    && !id.Contains(']')
                    && !id.StartsWith('-')
                    && ScoopSourcesAreReadable(request.Operation, source, id);

            case Manager.Vcpkg:
                return !elevated
                    && !Refuses(used, OptIn.Interactive, OptIn.SkipHashCheck, OptIn.CustomInstallLocation, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && architecture is null
                    && IsVcpkgTriplet(source)
                    && ParseVcpkgPortSpec(id) is { } spec
                    && (spec.Triplet is null || string.Equals(spec.Triplet, source, StringComparison.Ordinal));

            case Manager.Npm or Manager.Bun:
                (string onlySource, bool identifierIsKnown) = manager == Manager.Npm
                    ? ("npm", NpmNames(id) is not null)
                    : ("Bun", IsNpmRegistryName(id));
                bool uninstallVersionUnpassable = manager == Manager.Npm
                    && uninstall
                    && request.Package.Version is { } uninstallVersion
                    && Unpassable(uninstallVersion);

                return Text.EqualsAsciiIgnoreCase(source, onlySource)
                    && !elevated
                    && !Refuses(used, OptIn.Interactive, OptIn.SkipHashCheck, OptIn.CustomInstallLocation, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && !hasConcreteArchitecture
                    && identifierIsKnown
                    && !id.Contains('%')
                    && !uninstallVersionUnpassable;

            case Manager.Cargo:
                return Text.EqualsAsciiIgnoreCase(source, "crates.io")
                    && !elevated
                    && !Refuses(used, OptIn.Interactive, OptIn.SkipHashCheck, OptIn.NoUpgrade, OptIn.UninstallPrevious, OptIn.PrePostCommands, OptIn.KillBeforeOperation)
                    && !hasConcreteArchitecture
                    && id.Length <= 64
                    && !id.StartsWith('-')
                    && id.All(static c => Ascii.IsLetterOrDigit(c) || c is '-' or '_')
                    && !(location is not null && HasBatchCharacter(location))
                    && !(uninstall && request.Package.Version is not null);

            case Manager.Pip:
                return Text.EqualsAsciiIgnoreCase(source, "pip")
                    && !elevated
                    && !Refuses(used, OptIn.Interactive, OptIn.SkipHashCheck, OptIn.CustomInstallLocation, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && !hasConcreteArchitecture
                    && Ascii.IsLetterOrDigit(id[0])
                    && Ascii.IsLetterOrDigit(id[^1])
                    && id.All(static c => Ascii.IsLetterOrDigit(c) || c is '.' or '_' or '-')
                    && !(uninstall && request.Package.Version is not null);

            case Manager.Dotnet:
                return (uninstall || Text.EqualsAsciiIgnoreCase(source, "nuget.org"))
                    && request.Scope != Scope.Machine
                    && !Refuses(used, OptIn.Interactive, OptIn.SkipHashCheck, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && !(uninstall && architecture is not null);

            case Manager.Chocolatey:
                return request.Scope != Scope.User
                    && architecture is not (Architecture.Arm64 or Architecture.Neutral)
                    && !(uninstall && architecture is not null)
                    && !Refuses(used, OptIn.CustomInstallLocation, OptIn.NoUpgrade, OptIn.UninstallPrevious)
                    && !(uninstall && used.Contains(OptIn.SkipHashCheck))
                    && id.Length <= 100
                    && !id.StartsWith('-')
                    && !id.StartsWith('.')
                    && id.All(static c => Ascii.IsLetterOrDigit(c) || c is '.' or '-' or '_')
                    && !Ascii.EndsWithIgnoreCase(id, ".config")
                    && !Ascii.EndsWithIgnoreCase(id, ".nupkg")
                    && !Text.EqualsAsciiIgnoreCase(id, "all")
                    && (uninstall || IsPlainSourceName(source));

            default:
                // The broker builds no command for Apt, Dnf, Flatpak, Homebrew, Pacman and Snap.
                return false;
        }
    }

    private static bool Unpassable(string text) => text.Contains('\0') || text.Contains('\n') || text.Contains('\r');

    private static bool Refuses(HashSet<OptIn> used, params OptIn[] optIns) => optIns.Any(used.Contains);

    /// <summary>Returns whether the request's <c>Package.Version</c>, when present, is one its manager can pin and has characters the broker passes (§managers).</summary>
    private static bool VersionIsReadable(PackageRequest request)
    {
        if (request.Package.Version is not { } version)
        {
            return true;
        }

        switch (request.Manager)
        {
            case Manager.Scoop or Manager.Vcpkg:
                return false;
            case Manager.Bun:
                return PolicyVersion.IsSemanticVersion(version);
            case Manager.Pip:
                return version.All(static c => Ascii.IsLetterOrDigit(c) || c is '.' or '!' or '+' or '-' or '_');
            default:
                string added = request.Manager switch
                {
                    Manager.Npm => "~*",
                    Manager.Cargo => "=~*",
                    Manager.Dotnet => "[](),*",
                    Manager.PowerShell7 => "[](),* ",
                    _ => string.Empty,
                };
                return request.Operation == Operation.Uninstall
                    || (!version.StartsWith('-')
                        && version.All(c => Ascii.IsLetterOrDigit(c) || c is '.' or '-' or '+' or '_' || added.Contains(c, StringComparison.Ordinal)));
        }
    }

    private static bool StartsWithWhiteSpace(string text)
        => text.EnumerateRunes().Take(1).Any(static rune => Text.IsWhiteSpace(rune.Value));

    private static bool EndsWithWhiteSpace(string text)
    {
        int last = -1;
        foreach (Rune rune in text.EnumerateRunes())
        {
            last = rune.Value;
        }

        return last >= 0 && Text.IsWhiteSpace(last);
    }

    /// <summary>Returns whether <paramref name="text"/> has a character the broker cannot pass to a manager that it runs through a batch file (§managers).</summary>
    private static bool HasBatchCharacter(string text) => text.IndexOfAny(BatchCharacters) >= 0;

    /// <summary>Returns whether <paramref name="name"/> is a plain source name (§managers).</summary>
    private static bool IsPlainSourceName(string name)
        => name.Length > 0
            && Ascii.IsLetterOrDigit(name[0])
            && name.All(static c => Ascii.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ');

    private static WingetOption? WingetLongOption(string name)
    {
        foreach ((string longName, WingetOption option) in WingetLongOptions)
        {
            if (Text.EqualsAsciiIgnoreCase(longName, name))
            {
                return option;
            }
        }

        return null;
    }

    private static WingetOption? WingetShortOption(char name) => name switch
    {
        'l' => WingetOption.Location,
        'a' => WingetOption.Architecture,
        'i' => WingetOption.Interactive,
        'v' => WingetOption.Version,
        's' or 'm' => WingetOption.Source,
        'r' => WingetOption.UpgradeAll,
        _ => null,
    };

    private static bool TakesValue(WingetOption option)
        => option is WingetOption.Location or WingetOption.Scope or WingetOption.Architecture or WingetOption.InstallerArguments or WingetOption.Version or WingetOption.Source;

    /// <summary>Reads WinGet custom parameters, or returns null when one would ask for an opt-in, change the source or upgrade every package (§manager-winget).</summary>
    private static ParameterEffects? ReadWingetParameters(Operation operation, IReadOnlyList<string> parameters)
    {
        ParameterEffects effects = new();
        int index = 0;

        while (index < parameters.Count)
        {
            string element = parameters[index];
            index++;

            if (element == "--")
            {
                break;
            }

            int equals = element.IndexOf('=');
            string names = equals < 0 ? element : element[..equals];
            List<WingetOption> namedOptions = [];
            bool takesValue;
            if (names.StartsWith("--", StringComparison.Ordinal))
            {
                if (WingetLongOption(names[2..]) is { } longOption)
                {
                    namedOptions.Add(longOption);
                }

                takesValue = true;
            }
            else if (names.StartsWith('-') && element.Length > 1)
            {
                string shorts = names[1..];
                foreach (char shortName in shorts)
                {
                    if (WingetShortOption(shortName) is { } shortOption)
                    {
                        namedOptions.Add(shortOption);
                    }
                }

                takesValue = shorts.EnumerateRunes().Count() == 1;
            }
            else
            {
                continue;
            }

            foreach (WingetOption option in namedOptions)
            {
                string? value = null;
                if (TakesValue(option) && takesValue)
                {
                    if (equals >= 0)
                    {
                        value = element[(equals + 1)..];
                    }
                    else if (index < parameters.Count)
                    {
                        value = parameters[index];
                        index++;
                    }
                }

                switch (option)
                {
                    case WingetOption.Location
                        or WingetOption.Interactive
                        or WingetOption.InstallerArguments
                        or WingetOption.SkipHashCheck
                        or WingetOption.NoUpgrade
                        or WingetOption.UninstallPrevious
                        or WingetOption.Source:
                        return null;
                    case WingetOption.UpgradeAll when operation == Operation.Update:
                        return null;
                    case WingetOption.Scope:
                        effects.Scopes.Add(ParseScopeValue(value));
                        break;
                    case WingetOption.Architecture:
                        effects.Architectures.Add(ParseArchitectureValue(value));
                        break;
                    case WingetOption.Version:
                        effects.SelectsVersion = true;
                        break;
                }
            }
        }

        return effects;
    }

    /// <summary>Returns the scope that <paramref name="value"/> names ignoring ASCII case, or null when it names none.</summary>
    private static Scope? ParseScopeValue(string? value)
        => value is null ? null : Enum.GetValues<Scope>().Cast<Scope?>().FirstOrDefault(scope => Text.EqualsAsciiIgnoreCase(ClosedSet.NameOf(scope!.Value), value));

    /// <summary>Returns the architecture that <paramref name="value"/> names ignoring ASCII case, or null when it names none.</summary>
    private static Architecture? ParseArchitectureValue(string? value)
        => value is null ? null : Enum.GetValues<Architecture>().Cast<Architecture?>().FirstOrDefault(architecture => Text.EqualsAsciiIgnoreCase(ClosedSet.NameOf(architecture!.Value), value));

    /// <summary>Returns whether a Scoop custom parameter makes the request unreadable (§manager-scoop).</summary>
    private static bool ScoopParameterIsRefused(string parameter)
    {
        if (parameter is "-" or "--" or "--%"
            || !parameter.StartsWith('-')
            || parameter.EnumerateRunes().Any(static rune => Text.IsWhiteSpace(rune.Value)))
        {
            return true;
        }

        if (parameter.StartsWith("--", StringComparison.Ordinal))
        {
            // A long option's name ends at the element's first `=` and matches ignoring ASCII case.
            int equals = parameter.IndexOf('=');
            string name = Ascii.ToLower(equals < 0 ? parameter[2..] : parameter[2..equals]);
            return name is "global" or "all" or "arch" or "skip-hash-check";
        }

        // Every character of a short cluster after its `-`, including `=` and what follows, names an option.
        return parameter.Any(static c => c > '\u007F')
            || Ascii.ToLower(parameter).AsSpan().IndexOfAny('g', 'a', 's') >= 0;
    }

    /// <summary>Returns whether a custom parameter is an option whose name has a code point above U+007F (§reading).</summary>
    /// <remarks>A manager that compares option names ignoring case may read such a name as an ASCII option.</remarks>
    private static bool HasNonAsciiOptionName(string parameter)
    {
        if (!parameter.StartsWith('-'))
        {
            return false;
        }

        string rest = parameter.TrimStart('-');
        int equals = rest.IndexOf('=');
        string name = equals < 0 ? rest : rest[..equals];
        return name.Any(static c => c > '\u007F');
    }

    /// <summary>Returns whether <paramref name="text"/> is a Scoop manifest URL or local path (§manager-scoop).</summary>
    private static bool IsScoopManifest(string text)
    {
        string afterSlashes = text.TrimStart('/');
        return text.Contains("...", StringComparison.Ordinal)
            || text.Contains(":\\", StringComparison.Ordinal)
            || text.Contains("\\\\", StringComparison.Ordinal)
            || Ascii.StartsWithIgnoreCase(afterSlashes, "http://")
            || Ascii.StartsWithIgnoreCase(afterSlashes, "https://")
            || Ascii.StartsWithIgnoreCase(afterSlashes, "ftp://")
            || Ascii.StartsWithIgnoreCase(afterSlashes, "ftps://");
    }

    /// <summary>Returns whether another text fetches the same manifest URL, which a <c>Source</c> selector or a <c>Packages</c> pattern naming this one would not match (§manager-scoop).</summary>
    /// <remarks>A percent-encoded character, a fragment, an explicit port, an empty host, a trailing <c>.</c> on the host, a host whose last label starts with a digit and a dot segment each can allow another text.</remarks>
    private static bool HasAlternateSpelling(string url)
    {
        if (url.Contains('%') || url.Contains('#'))
        {
            return true;
        }

        string? afterScheme = Ascii.StartsWithIgnoreCase(url, "http://")
            ? url["http://".Length..]
            : Ascii.StartsWithIgnoreCase(url, "https://") ? url["https://".Length..] : null;
        if (afterScheme is null)
        {
            return false;
        }

        int slash = afterScheme.IndexOf('/');
        string host = slash < 0 ? afterScheme : afterScheme[..slash];
        string path = slash < 0 ? string.Empty : afterScheme[(slash + 1)..];

        // A numeric host, such as `192.168.0.1`, `3232235777` or `0xc0.0xa8.0.1`, has other spellings.
        string lastLabel = host[(host.LastIndexOf('.') + 1)..];
        return host.Length == 0
            || host.Contains(':')
            || host.EndsWith('.')
            || (lastLabel.Length > 0 && Ascii.IsDigit(lastLabel[0]))
            || path.Split('/').Any(static segment => segment is "." or "..");
    }

    /// <summary>Returns whether the request's source name and identifier name exactly one Scoop manifest to install or one app (§manager-scoop).</summary>
    private static bool ScoopSourcesAreReadable(Operation operation, string source, string id)
    {
        bool namesOneEntry;
        if (IsScoopManifest(source) || IsScoopManifest(id))
        {
            // Scoop acts on an installed app it derives from the URL of an Update or Uninstall, which the request does not name, and may split the text after an `@` off the URL as a version.
            // The source equals the identifier here, so one spelling check covers both.
            namesOneEntry = operation == Operation.Install
                && string.Equals(id, source, StringComparison.Ordinal)
                && (Ascii.StartsWithIgnoreCase(id, "http://") || Ascii.StartsWithIgnoreCase(id, "https://"))
                && !id.Contains('@')
                && !HasAlternateSpelling(id);
        }
        else
        {
            namesOneEntry = IsScoopWord(source) && IsScoopWord(id) && !Ascii.EndsWithIgnoreCase(id, ".json");
        }

        return namesOneEntry && !source.EndsWith('.') && !id.EndsWith('.');
    }

    private static bool IsScoopWord(string text) => text.Length > 0 && text.All(static c => Ascii.IsLetterOrDigit(c) || c is '-' or '_' or '.');

    /// <summary>Reads the identifier of a request whose command <see cref="CommandIsBuilt"/> accepted.</summary>
    private static Identity ReadIdentity(Manager manager, string id)
    {
        switch (manager)
        {
            case Manager.Npm:
                return new Identity(NpmNames(id) ?? [], false);
            case Manager.Vcpkg:
                return new Identity(ParseVcpkgPortSpec(id) is { } spec ? [spec.Port] : [], false);
            case Manager.Bun or Manager.Scoop or Manager.Winget or Manager.PowerShell or Manager.PowerShell7:
                // WinGet and PowerShell receive the identifier whole, a bucket's app names contain no `@`, and a manifest URL or path is fetched as given.
                return new Identity([id], false);
            default:
                int at = id.LastIndexOf('@');
                return at > 0 ? new Identity([id[..at]], true) : new Identity([id], false);
        }
    }

    /// <summary>Returns the names an Npm identifier names, or null when it is neither a registry name nor an alias (§manager-npm).</summary>
    private static List<string>? NpmNames(string id)
    {
        if (IsNpmRegistryName(id))
        {
            return [id];
        }

        int colon = id.IndexOf(':');
        if (colon < 0)
        {
            return null;
        }

        string alias = id[..colon];
        string target = id[(colon + 1)..];
        int at = target.LastIndexOf('@');
        if (at > 0)
        {
            target = target[..at];
        }

        return IsNpmRegistryName(alias) && IsNpmRegistryName(target) ? [alias, target] : null;
    }

    /// <summary>Returns whether <paramref name="name"/> is an npm registry name (§manager-npm).</summary>
    private static bool IsNpmRegistryName(string name)
    {
        bool shape;
        if (name.StartsWith('@'))
        {
            string scoped = name[1..];
            int slash = scoped.IndexOf('/');
            shape = slash >= 0 && IsNpmNamePart(scoped[..slash]) && IsNpmNamePart(scoped[(slash + 1)..]);
        }
        else
        {
            shape = IsNpmNamePart(name);
        }

        // The name is ASCII here, so its length in characters is its length in bytes.
        return shape
            && name.Length <= 214
            && !Ascii.EndsWithIgnoreCase(name, ".tgz")
            && !Ascii.EndsWithIgnoreCase(name, ".tar")
            && !Ascii.EndsWithIgnoreCase(name, ".tar.gz");
    }

    private static bool IsNpmNamePart(string part)
        => part.Length > 0
            && part[0] is not ('-' or '.' or '_')
            && part.All(static c => Ascii.IsLetterOrDigit(c) || c is '-' or '.' or '_' or '~');

    /// <summary>Returns whether <paramref name="text"/> is a Vcpkg triplet (§manager-vcpkg).</summary>
    private static bool IsVcpkgTriplet(string text)
        => text.Length > 0 && text.All(static c => Ascii.IsLetterOrDigit(c) || c is '-' or '_' or '.');

    private static bool IsVcpkgName(string text)
        => text.Length > 0
            && text[0] != '-'
            && text.All(static c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    /// <summary>Splits a Vcpkg port spec into its port and its triplet, or returns null when <paramref name="id"/> is not a port spec (§manager-vcpkg).</summary>
    private static (string Port, string? Triplet)? ParseVcpkgPortSpec(string id)
    {
        string head = id;
        string? triplet = null;
        int colon = id.IndexOf(':');
        if (colon >= 0)
        {
            head = id[..colon];
            triplet = id[(colon + 1)..];
        }

        string port = head;
        string? features = null;
        int bracket = head.IndexOf('[');
        if (bracket >= 0)
        {
            port = head[..bracket];
            string afterBracket = head[(bracket + 1)..];
            if (!afterBracket.EndsWith(']'))
            {
                return null;
            }

            features = afterBracket[..^1];
        }

        bool valid = IsVcpkgName(port)
            && (features is null || features.Split(',').All(IsVcpkgName))
            && (triplet is null || IsVcpkgTriplet(triplet));
        return valid ? (port, triplet) : null;
    }

    private static CanonicalForm CanonicalFormOf(Manager manager, bool manifestSource) => manager switch
    {
        Manager.Npm or Manager.Bun or Manager.Winget => CanonicalForm.Exact,
        Manager.Scoop when manifestSource => CanonicalForm.Exact,
        Manager.Cargo => CanonicalForm.Cargo,
        Manager.Pip => CanonicalForm.Pip,
        _ => CanonicalForm.Lowercase,
    };

    /// <summary>Returns the concrete version, or null when the version is unknown (§missing-version).</summary>
    private static string? ConcreteVersion(Manager manager, string? version, Identity identity, ParameterEffects parameters)
    {
        if (version is null || identity.SelectsVersion || parameters.SelectsVersion)
        {
            return null;
        }

        bool resolvedExactly = manager switch
        {
            Manager.Scoop or Manager.Vcpkg => false,
            Manager.Npm or Manager.Bun => PolicyVersion.IsSemanticVersion(version),
            Manager.Cargo or Manager.Dotnet => PolicyVersion.TryParse(version, out PolicyVersion? parsed) && parsed.ReleaseCount >= 3,
            Manager.PowerShell7 => PolicyVersion.TryParse(version, out _),
            Manager.Pip => version.Split('.').All(Ascii.IsDigits),
            _ => true,
        };

        return resolvedExactly ? version : null;
    }

    /// <summary>Returns the scope, or null when it is unknown.</summary>
    private static Scope? ReadScope(Manager manager, Operation operation, Scope? requested, ParameterEffects parameters)
    {
        if (manager == Manager.Winget)
        {
            List<Scope?> settings = [];
            if (requested is not null)
            {
                settings.Add(requested);
            }

            settings.AddRange(parameters.Scopes);
            return settings.Count == 1 ? settings[0] : null;
        }

        if (manager is Manager.Pip or Manager.PowerShell or Manager.PowerShell7 && operation == Operation.Uninstall)
        {
            return null;
        }

        return manager == Manager.Chocolatey ? requested ?? Scope.Machine : requested ?? Scope.User;
    }

    /// <summary>Returns the architecture, or null when it is unknown.</summary>
    private static Architecture? ReadArchitecture(Manager manager, Architecture? requested, string sourceName, ParameterEffects parameters)
    {
        switch (manager)
        {
            case Manager.Winget:
                List<Architecture?> settings = [];
                if (requested is not null)
                {
                    settings.Add(requested);
                }

                settings.AddRange(parameters.Architectures);
                return settings.Count == 1 ? settings[0] : null;
            case Manager.Vcpkg:
                string triplet = Ascii.ToLower(sourceName);
                if (triplet.StartsWith("x86-", StringComparison.Ordinal))
                {
                    return Architecture.X86;
                }

                if (triplet.StartsWith("x64-", StringComparison.Ordinal))
                {
                    return Architecture.X64;
                }

                return triplet.StartsWith("arm64-", StringComparison.Ordinal) ? Architecture.Arm64 : null;
            case Manager.Npm or Manager.Bun or Manager.Cargo or Manager.Pip:
                return requested ?? Architecture.Neutral;
            case Manager.Dotnet when requested == Architecture.Neutral:
                return null;
            case Manager.Chocolatey when requested == Architecture.X64:
                return null;
            case Manager.PowerShell or Manager.PowerShell7:
                return Architecture.Neutral;
            default:
                return requested;
        }
    }

    /// <summary>Returns the normalized form of <paramref name="text"/> when it is a plain local path, or null when it is not (§install-location).</summary>
    // UNTESTED: this method reads only the text of the path and never asks the operating system what a drive or path refers to.
    // Both implementations must give the same result on any machine, and the suite cannot run on every drive layout and environment.
    // When changing it, check that no file-system, environment or operating-system API is called on this path.
    private static string? NormalizePlainLocalPath(string text)
    {
        if (text.Length < 3 || !Ascii.IsLetter(text[0]) || text[1] != ':' || text[2] is not ('\\' or '/'))
        {
            return null;
        }

        StringBuilder normalized = new();
        normalized.Append(Ascii.ToUpper(text[0])).Append(":\\");

        bool first = true;
        foreach (string segment in text[3..].Split(['\\', '/']))
        {
            if (segment.Length == 0)
            {
                continue;
            }

            bool valid = segment is not ("." or "..")
                && segment[0] != ' '
                && segment[^1] is not ('.' or ' ')
                && !segment.Any(static c => c is <= '\u001F' or (>= '\u007F' and <= '\u009F') or ':' or '*' or '?' or '"' or '<' or '>' or '|');
            if (!valid)
            {
                return null;
            }

            if (!first)
            {
                normalized.Append('\\');
            }

            normalized.Append(segment);
            first = false;
        }

        return normalized.ToString();
    }

    /// <summary>What a request's custom parameters do to its properties, according to its manager's reading.</summary>
    private sealed class ParameterEffects
    {
        /// <summary>Gets each scope an option sets, null when it sets no valid scope.</summary>
        internal List<Scope?> Scopes { get; } = [];

        /// <summary>Gets each architecture an option sets, null when it sets no valid architecture.</summary>
        internal List<Architecture?> Architectures { get; } = [];

        /// <summary>Gets or sets whether a custom parameter selects the version.</summary>
        internal bool SelectsVersion { get; set; }
    }

    /// <summary>The package names an identifier names, and whether it selects a version (§package-identity).</summary>
    /// <param name="Names">The names as written, which the caller puts in canonical form.</param>
    /// <param name="SelectsVersion">Whether the identifier selects the version.</param>
    private sealed record Identity(IReadOnlyList<string> Names, bool SelectsVersion);
}