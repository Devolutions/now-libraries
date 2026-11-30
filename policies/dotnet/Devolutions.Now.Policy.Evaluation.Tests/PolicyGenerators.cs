using CsCheck;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>Generators of valid policies, requests and evaluation times over a small vocabulary, so that generated rules often apply to generated requests.</summary>
internal static class PolicyGenerators
{
    private static readonly string[] CommonManagers = ["Winget", "Chocolatey", "Npm", "Scoop", "Pip"];
    private static readonly string[] Sources = ["winget", "chocolatey", "npm", "main", "pip", "other"];
    private static readonly string[] Operations = ["Install", "Update", "Uninstall"];
    private static readonly string[] PackagePatterns = ["Contoso.*", "contoso.tool", "*", "react", "React", "Fab*", "my-*"];
    private static readonly string[] PackageIds = ["Contoso.Tool", "react", "React", "my-react:react", "Fabrikam.App", "git", "a@1.0"];

    // Versions in ascending order, so that a bound pair taken in order is a valid range.
    private static readonly string[] Bounds = ["0.9", "1.0", "1.2.3-beta", "1.2.3", "2.0"];
    private static readonly string[] Versions = ["1.0", "1.2.3", "1.2.3-beta", "2.0.0", "3.0.0", "latest"];
    private static readonly string[] Scopes = ["User", "Machine"];
    private static readonly string[] Architectures = ["X86", "X64", "Arm64", "Neutral"];
    private static readonly string[] Elevations = ["NonElevated", "Elevated"];
    private static readonly string[] SimpleOptIns = ["Interactive", "SkipHashCheck", "InstallerArguments", "PrePostCommands", "KillBeforeOperation", "UninstallPrevious", "NoUpgrade"];
    private static readonly string[] ParameterPatterns = ["/quiet", "/Q*", "--override", "*", "/log=*", "-i"];
    private static readonly string[] LocationPatterns = ["C:/Apps/*", "C:\\Apps", "*", "D:/*", "c:\\apps\\tool"];
    private static readonly string[] Parameters = ["/quiet", "/log=x", "--override", "-i", "--location", "C:\\Apps", "-s"];
    private static readonly string[] Locations = ["C:\\Apps\\Tool", "D:\\x", "c:/apps", "relative"];
    private static readonly string[] TimeTexts = ["2026-01-01T00:00:00Z", "2026-03-01T00:00:00Z", "2026-06-01T00:00:00Z", "2027-01-01T00:00:00Z"];

    /// <summary>Generates a manager name, mostly one of a few so that rules often apply, and sometimes any manager.</summary>
    private static readonly Gen<string> ManagerName = Gen.Frequency(
        (9, (IGen<string>)Gen.OneOfConst(CommonManagers)),
        (1, Gen.OneOfConst(Enum.GetNames<Manager>())));

    private static readonly Gen<GenSelector> Selector = Gen.Frequency(
        (1, (IGen<GenSelector>)Gen.Select(
            ManagerName,
            OptionalRef(60, Gen.OneOfConst(Sources)),
            (manager, source) => new GenSelector(manager, source))),
        (1, Gen.OneOfConst(new GenSelector("Winget", "winget"), new GenSelector("Chocolatey", "chocolatey"), new GenSelector("Npm", "npm"), new GenSelector("Pip", "pip"), new GenSelector("Scoop", "main"))));

    private static readonly Gen<GenOptIn> OptIn = Gen.Frequency(
        (1, (IGen<GenOptIn>)Gen.OneOfConst(SimpleOptIns).Select(name => new GenOptIn(name, [], []))),
        (1, Gen.Select(NonEmptySubset(ParameterPatterns), Gen.Shuffle(ParameterPatterns, 0, 1), (patterns, except) => new GenOptIn("CustomParameters", patterns, except))),
        (1, Gen.Select(NonEmptySubset(LocationPatterns), Gen.Shuffle(LocationPatterns, 0, 1), (patterns, except) => new GenOptIn("CustomInstallLocation", patterns, except))));

    /// <summary>Generates a valid policy whose rules are named <c>r0</c>, <c>r1</c> and so on.</summary>
    internal static readonly Gen<GenPolicy> Policy = Gen.Select(
        OptionalRef(30, Gen.OneOfConst(TimeTexts[..2])),
        OptionalRef(30, Gen.OneOfConst(TimeTexts[2..])),
        OptionalVal(50, Gen.Bool),
        Selector.Array[0, 7],
        Rule(Gen.Int[0, 99].Select(roll => roll < 40)).Array[0, 6],
        (validFrom, validUntil, audit, trusted, rules) => new GenPolicy(
            validFrom,
            validUntil,
            audit,
            trusted,
            [.. rules.Select((rule, idx) => rule with { Id = $"r{idx}" })]));

    /// <summary>Generates an evaluation time on either side of the generated validity windows.</summary>
    internal static readonly Gen<Timestamp> Time = Gen.OneOfConst(TimeTexts).Select(text =>
    {
        Assert.True(Timestamp.TryParse(text, out Timestamp time), text);
        return time;
    });

    /// <summary>Generates a well-formed request.</summary>
    internal static readonly Gen<PackageRequest> Request = Gen.Select(
        Gen.OneOfConst(Enum.GetValues<Operation>()),
        ManagerName.Select(Enum.Parse<Manager>),
        OptionalRef(15, Gen.OneOfConst(Sources)),
        Gen.OneOfConst(PackageIds),
        OptionalRef(80, Gen.OneOfConst(Versions)),
        OptionalVal(50, Gen.OneOfConst(Enum.GetValues<Architecture>())),
        Gen.OneOfConst(Enum.GetValues<Elevation>()),
        OptInChoicesGen(),
        BuildRequest);

    /// <summary>Generates a request that is a generated well-formed one with some of its strings replaced by arbitrary text and some of its members made not well-formed.</summary>
    internal static readonly Gen<PackageRequest> ArbitraryRequest = Gen.Select(
        Request,
        Gen.Select(Substitute(128), Substitute(256), Substitute(128), Substitute(2048)),
        Gen.Select(Substitute(512), Substitute(128), Substitute(2048), Gen.Int[0, 99]),
        (request, first, second) => Substituted(request, first, second.Item1, second.Item2, second.Item3, second.Item4));

    /// <summary>Generates a rule that is valid in any policy, with an empty id for the caller to set.</summary>
    internal static Gen<GenRule> Rule(Gen<bool> deny) => Gen.Select(
        deny,
        OptionalVal(20, Gen.Bool),
        OptionalRef(50, Gen.OneOfConst("", "Reason")),
        Selection(nonTrivial: false),
        Selection(nonTrivial: true).Array[0, 1],
        OptIn.Array[0, 3],
        (isDeny, enabled, reason, select, except, optIns) => new GenRule(
            string.Empty,
            isDeny,
            enabled,
            reason,
            select,
            except,

            // A grant or forbid object has each opt-in once.
            [.. optIns.GroupBy(optIn => optIn.Name).Select(group => group.First())]));

    /// <summary>Generates text of up to <paramref name="maxBytes"/> UTF-8 bytes or a little over, in several alphabets, lone surrogates included.</summary>
    internal static Gen<string> ArbitraryText(int maxBytes)
    {
        static Gen<string> Of(Gen<char> alphabet, int max) => alphabet.Array[0, max].Select(chars => new string(chars));
        return Gen.Frequency(
            (3, (IGen<string>)Of(Gen.Char[char.MinValue, char.MaxValue], 12)),
            (3, Of(Gen.Char["-azAZ09:@\\/=\""], 12)),
            (2, Of(Gen.Char["abc.-"], 12)),

            // Around the length limit, in one-byte and three-byte characters.
            (1, Gen.Int[maxBytes - 1, maxBytes + 1].Select(length => new string('a', length))),
            (1, Gen.Int[maxBytes / 3 - 1, maxBytes / 3 + 1].Select(length => new string('€', length))));
    }

    private static Gen<T?> OptionalRef<T>(int percentPresent, Gen<T> gen)
        where T : class
        => Gen.Select(Gen.Int[0, 99], gen, (roll, value) => roll < percentPresent ? value : null);

    private static Gen<T?> OptionalVal<T>(int percentPresent, Gen<T> gen)
        where T : struct
        => Gen.Select(Gen.Int[0, 99], gen, (roll, value) => roll < percentPresent ? (T?)value : null);

    private static Gen<T[]> NonEmptySubset<T>(T[] values) => Gen.Shuffle(values, 1, values.Length);

    private static Gen<GenSelection> Selection(bool nonTrivial)
    {
        Gen<GenVersion> version = Gen.Select(
            OptionalVal(50, Gen.Int[0, Bounds.Length - 1]),
            OptionalVal(50, Gen.Int[0, Bounds.Length - 1]),
            Gen.Bool,
            (low, high, exclude) =>
            {
                // Bounds are in ascending order, so the lower index is the minimum.
                (int? min, int? max) = low is { } a && high is { } b ? (Math.Min(a, b), Math.Max(a, b)) : (low, high);
                return new GenVersion(min is { } m ? Bounds[m] : null, max is { } n ? Bounds[n] : null, exclude);
            })
            .Where(condition => condition.Minimum is not null || condition.Maximum is not null || condition.ExcludePrerelease);

        Gen<GenSelection> selection = Gen.Select(
            OptionalRef(15, NonEmptySubset(Operations)),
            OptionalRef(15, Selector.Array[1, 2]),
            OptionalRef(25, NonEmptySubset(PackagePatterns)),
            OptionalRef(15, version),
            OptionalRef(15, NonEmptySubset(Scopes)),
            OptionalRef(15, NonEmptySubset(Architectures)),
            OptionalRef(15, Gen.OneOfConst(Elevations)),
            (operations, sources, packages, versionCondition, scopes, architectures, elevation) =>
            {
                GenSelection result = new(operations, sources, packages, versionCondition, scopes, architectures, elevation);

                // A version condition and a named source need operations that exclude Uninstall.
                bool namesASource = sources?.Any(selector => selector.Source is not null) ?? false;
                if (versionCondition is not null || namesASource)
                {
                    string[] installs = [.. (operations ?? []).Where(operation => operation != "Uninstall")];
                    result = result with { Operations = installs.Length == 0 ? ["Install"] : installs };
                }

                return result;
            });

        // An Except entry is not empty.
        return nonTrivial ? selection.Where(value => !value.IsEmpty) : selection;
    }

    private static Gen<OptInChoices> OptInChoicesGen() => Gen.Select(
        OptionalVal(50, Gen.OneOfConst(Enum.GetValues<Scope>())),
        Gen.Int[0, 99].Select(roll => roll < 12).Array[4],
        OptionalRef(10, Gen.OneOfConst(Locations)),
        OptionalRef(30, Gen.Shuffle(Parameters, 1, 2)),
        OptionalRef(35, Gen.Const("cmd")),
        OptionalRef(35, Gen.Const("tool.exe")),
        OptionalVal(15, Gen.OneOfConst(Enum.GetValues<InstallerArgumentsMode>())),
        Gen.Int[0, 99],
        (scope, flags, location, parameters, pre, kill, mode, roll) => new OptInChoices(scope, flags, location, parameters, pre, kill, mode, roll < 85));

    private static PackageRequest BuildRequest(
        Operation operation,
        Manager manager,
        string? source,
        string id,
        string? version,
        Architecture? architecture,
        Elevation elevation,
        OptInChoices choices)
    {
        // Most requests use the source their manager reads, so that few are unreadable.
        string usualSource = manager switch
        {
            Manager.Winget => "winget",
            Manager.Chocolatey => "chocolatey",
            Manager.Npm => "npm",
            Manager.Pip => "pip",
            _ => "main",
        };

        Scope? scope = choices.Scope;
        bool[] flags = choices.Flags;
        string? location = choices.Location;

        // Scoop cannot pin a version, so it rarely gets one.
        string? requestVersion = manager == Manager.Scoop ? null : version;

        if (choices.Tidy)
        {
            // Each manager reads only some scopes, architectures, opt-ins and package names, so a tidy request keeps to what its manager reads.
            // The rest of the requests are left as drawn, and most of those are unreadable.
            bool plain = manager is Manager.Npm or Manager.Pip or Manager.Scoop;
            if (plain && scope == Scope.Machine || manager == Manager.Chocolatey && scope == Scope.User)
            {
                scope = null;
            }

            if (plain)
            {
                elevation = Elevation.NonElevated;
            }

            if (manager != Manager.Winget)
            {
                location = null;
                flags = [flags[0] && manager == Manager.Chocolatey, flags[1] && manager == Manager.Chocolatey, false, false];
                if (id.Contains(':', StringComparison.Ordinal) || id.Contains('@', StringComparison.Ordinal))
                {
                    id = "react";
                }
            }

            if (manager == Manager.Npm)
            {
                id = id.ToLowerInvariant();
            }

            if (operation == Operation.Uninstall)
            {
                requestVersion = null;
            }

            architecture = manager switch
            {
                Manager.Winget => architecture,
                Manager.Chocolatey => architecture is Architecture.X86 or Architecture.X64 && operation != Operation.Uninstall ? architecture : null,
                Manager.Scoop => architecture is Architecture.X86 or Architecture.X64 or Architecture.Arm64 && operation == Operation.Install ? architecture : null,
                _ => architecture is Architecture.Neutral && manager != Manager.Scoop ? architecture : null,
            };
        }

        // A machine-wide request is elevated, as the wire contract requires.
        Elevation requestElevation = scope == Scope.Machine ? Elevation.Elevated : elevation;

        // Only WinGet and Scoop read custom parameters, and only WinGet reads installer arguments.
        CustomParameters? parameters = manager is Manager.Winget or Manager.Scoop && choices.Parameters is { } values
            ? new CustomParameters(values)
            : null;
        InstallerArguments? installerArguments = manager == Manager.Winget && choices.Mode is { } mode
            ? new InstallerArguments("/q", mode)
            : null;

        return new PackageRequest(
            operation,
            manager,
            new RequestSource(source ?? usualSource),
            new RequestPackage(id, requestVersion, architecture),
            scope,
            requestElevation,
            new RequestOptIns
            {
                Interactive = flags[0],
                SkipHashCheck = flags[1],
                UninstallPrevious = flags[2],
                NoUpgrade = flags[3],
                CustomInstallLocation = location is { } path ? new CustomInstallLocation(path) : null,
                CustomParameters = parameters,
                InstallerArguments = installerArguments,
                PrePostCommands = choices.PreCommand is { } pre ? new PrePostCommands(pre) : null,
                KillBeforeOperation = choices.Kill is { } process ? new KillBeforeOperation([process]) : null,
            });
    }

    /// <summary>Generates arbitrary text to replace a string of at most <paramref name="maxBytes"/> UTF-8 bytes in a request, or null to leave the string as it is.</summary>
    private static Gen<string?> Substitute(int maxBytes) => OptionalRef(20, ArbitraryText(maxBytes));

    private static PackageRequest Substituted(PackageRequest request, (string?, string?, string?, string?) first, string? parameter, string? process, string? command, int roll)
    {
        (string? source, string? id, string? version, string? location) = first;
        RequestOptIns optIns = request.OptIns ?? new RequestOptIns();
        if (location is not null && optIns.CustomInstallLocation is not null)
        {
            optIns = optIns with { CustomInstallLocation = new CustomInstallLocation(location) };
        }

        if (parameter is not null && optIns.CustomParameters is { } parameters)
        {
            optIns = optIns with { CustomParameters = new CustomParameters([parameter, .. parameters.Values.Skip(1)]) };
        }

        if (process is not null && optIns.KillBeforeOperation is not null)
        {
            optIns = optIns with { KillBeforeOperation = new KillBeforeOperation([process]) };
        }

        if (command is not null && optIns.PrePostCommands is not null)
        {
            optIns = optIns with { PrePostCommands = new PrePostCommands(command, null) };
        }

        // Members that are not well-formed in their own way: a contradiction, an empty list, an empty process list and a wildcard process.
        if (roll < 4)
        {
            request = request with { Scope = Scope.Machine, Elevation = Elevation.NonElevated };
        }
        else if (roll < 8)
        {
            optIns = optIns with { CustomParameters = new CustomParameters([]) };
        }
        else if (roll < 12)
        {
            optIns = optIns with { PrePostCommands = new PrePostCommands() };
        }
        else if (roll < 16)
        {
            optIns = optIns with { KillBeforeOperation = new KillBeforeOperation(["a*"]) };
        }
        else if (roll < 20)
        {
            optIns = optIns with { KillBeforeOperation = new KillBeforeOperation([]) };
        }


        return request with
        {
            Source = source is null ? request.Source : new RequestSource(source),
            Package = request.Package with { Id = id ?? request.Package.Id, Version = version ?? request.Package.Version },
            OptIns = optIns,
        };
    }

    private sealed record OptInChoices(
        Scope? Scope,
        bool[] Flags,
        string? Location,
        string[]? Parameters,
        string? PreCommand,
        string? Kill,
        InstallerArgumentsMode? Mode,
        bool Tidy);
}