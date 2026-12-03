namespace Devolutions.Now.Policy.Evaluation;

/// <summary>The well-formedness of a package request (CONTRACT.wire.md §package-request and §opt-ins).</summary>
/// <remarks>
/// A length counts UTF-8 bytes.
/// A string with an unpaired surrogate has no UTF-8 encoding, so it cannot be a member of a JSON request body and is not well-formed.
/// </remarks>
internal static class RequestValidation
{
    private const string PackageIdPunctuation = ".+_@/:[],#$%{}-";

    /// <summary>Returns a description of the first defect that makes <paramref name="request"/> not well-formed, or null when it is well-formed.</summary>
    internal static string? FindDefect(PackageRequest? request)
    {
        if (request is null)
        {
            return "the request is null";
        }

        if (!Enum.IsDefined(request.Operation))
        {
            return "Operation is not an operation";
        }

        if (!Enum.IsDefined(request.Manager))
        {
            return "Manager is not a manager";
        }

        if (!Enum.IsDefined(request.Elevation))
        {
            return "Elevation is not an elevation";
        }

        if (request.Scope is { } scope && !Enum.IsDefined(scope))
        {
            return "Scope is not a scope";
        }

        if (request.Scope == Scope.Machine && request.Elevation == Elevation.NonElevated)
        {
            return "Scope Machine contradicts Elevation NonElevated";
        }

        return FindSourceDefect(request.Source)
            ?? FindPackageDefect(request.Package)
            ?? FindOptInsDefect(request.OptIns);
    }

    private static string? FindSourceDefect(RequestSource? source)
        => source is null ? "Source is null" : FindStringDefect("Source.Name", source.Name, 128);

    private static string? FindPackageDefect(RequestPackage? package)
    {
        if (package is null)
        {
            return "Package is null";
        }

        string? defect = FindStringDefect("Package.Id", package.Id, 256);
        if (defect is not null)
        {
            return defect;
        }

        if (!package.Id.All(static c => Ascii.IsLetterOrDigit(c) || PackageIdPunctuation.Contains(c, StringComparison.Ordinal)))
        {
            return "Package.Id has a character outside its set";
        }

        if (package.Version is not null && FindStringDefect("Package.Version", package.Version, 128) is { } versionDefect)
        {
            return versionDefect;
        }

        return package.Architecture is { } architecture && !Enum.IsDefined(architecture)
            ? "Package.Architecture is not an architecture"
            : null;
    }

    private static string? FindOptInsDefect(RequestOptIns? optIns)
    {
        if (optIns is null)
        {
            return null;
        }

        string? defect = null;
        if (optIns.CustomInstallLocation is { } location)
        {
            defect = FindStringDefect("OptIns.CustomInstallLocation.Path", location.Path, 2048);
        }

        if (defect is null && optIns.CustomParameters is { } parameters)
        {
            defect = FindListDefect("OptIns.CustomParameters.Values", parameters.Values, 64, 512);
        }

        if (defect is null && optIns.InstallerArguments is { } arguments)
        {
            defect = FindStringDefect("OptIns.InstallerArguments.Arguments", arguments.Arguments, 2048)
                ?? (Enum.IsDefined(arguments.Mode) ? null : "OptIns.InstallerArguments.Mode is not a mode");
        }

        if (defect is null && optIns.PrePostCommands is { } commands)
        {
            defect = commands.Pre is null && commands.Post is null
                ? "OptIns.PrePostCommands has neither Pre nor Post"
                : FindOptionalStringDefect("OptIns.PrePostCommands.Pre", commands.Pre, 2048)
                    ?? FindOptionalStringDefect("OptIns.PrePostCommands.Post", commands.Post, 2048);
        }

        if (defect is null && optIns.KillBeforeOperation is { } kill)
        {
            defect = FindListDefect("OptIns.KillBeforeOperation.Processes", kill.Processes, 64, 128)
                ?? (kill.Processes.Any(static name => name.Contains('*') || name.Contains('?'))
                    ? "OptIns.KillBeforeOperation.Processes has a name with `*` or `?`"
                    : null);
        }

        return defect;
    }

    private static string? FindOptionalStringDefect(string member, string? value, int maxBytes)
        => value is null ? null : FindStringDefect(member, value, maxBytes);

    private static string? FindListDefect(string member, IReadOnlyList<string>? values, int maxCount, int maxBytes)
    {
        if (values is null)
        {
            return $"{member} is null";
        }

        if (values.Count < 1 || values.Count > maxCount)
        {
            return $"{member} does not have 1 to {maxCount} entries";
        }

        foreach (string? value in values)
        {
            if (FindStringDefect(member, value, maxBytes) is { } defect)
            {
                return defect;
            }
        }

        return null;
    }

    private static string? FindStringDefect(string member, string? value, int maxBytes)
    {
        if (value is null)
        {
            return $"{member} is null";
        }

        int bytes = Utf8Length(value);
        if (bytes < 0)
        {
            return $"{member} is not valid Unicode";
        }

        return bytes is >= 1 && bytes <= maxBytes ? null : $"{member} is not 1 to {maxBytes} bytes";
    }

    /// <summary>Returns the length of <paramref name="text"/> in UTF-8, or -1 when it has an unpaired surrogate.</summary>
    private static int Utf8Length(string text)
    {
        int bytes = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is >= (char)0xD800 and <= (char)0xDBFF && i + 1 < text.Length && text[i + 1] is >= (char)0xDC00 and <= (char)0xDFFF)
            {
                bytes += 4;
                i++;
            }
            else if (c is >= (char)0xD800 and <= (char)0xDFFF)
            {
                return -1;
            }
            else
            {
                bytes += c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            }
        }

        return bytes;
    }
}