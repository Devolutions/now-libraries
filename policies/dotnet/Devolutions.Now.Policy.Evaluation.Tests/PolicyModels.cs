using System.Text;

using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

internal sealed record GenSelector(string Manager, string? Source);

internal sealed record GenVersion(string? Minimum, string? Maximum, bool ExcludePrerelease);

internal sealed record GenSelection(
    string[]? Operations = null,
    GenSelector[]? Sources = null,
    string[]? Packages = null,
    GenVersion? Version = null,
    string[]? Scopes = null,
    string[]? Architectures = null,
    string? Elevation = null)
{
    internal bool IsEmpty => Operations is null && Sources is null && Packages is null && Version is null
        && Scopes is null && Architectures is null && Elevation is null;
}

internal sealed record GenOptIn(string Name, string[] Patterns, string[] Except);

internal sealed record GenRule(
    string Id,
    bool Deny,
    bool? Enabled,
    string? Reason,
    GenSelection Select,
    GenSelection[] Except,
    GenOptIn[] OptIns);

/// <summary>A policy as a model that is written as JSON text, so that a generator builds it and a property reorders it.</summary>
internal sealed record GenPolicy(
    string? ValidFrom,
    string? ValidUntil,
    bool? AuditMode,
    GenSelector[] TrustedSources,
    GenRule[] Rules)
{
    /// <summary>Writes the policy as a document without trailing whitespace, with its object members in the order they are listed here unless <paramref name="shuffler"/> reorders them.</summary>
    internal string ToJson(Shuffler? shuffler = null)
    {
        List<string> metadata =
        [
            "\"Id\":\"generated\"",
            "\"Publisher\":\"Contoso\"",
            "\"Revision\":1",
            "\"PublishedAt\":\"2026-01-01T00:00:00Z\"",
        ];
        if (ValidFrom is not null)
        {
            metadata.Add($"\"ValidFrom\":\"{ValidFrom}\"");
        }

        if (ValidUntil is not null)
        {
            metadata.Add($"\"ValidUntil\":\"{ValidUntil}\"");
        }

        List<string> members =
        [
            "\"PolicyFormatVersion\":\"2.0.0\"",
            "\"Metadata\":" + PolicyJson.Object(shuffler, metadata),
            "\"TrustedSources\":" + PolicyJson.Array(TrustedSources.Select(selector => PolicyJson.Selector(shuffler, selector))),
            "\"Rules\":" + PolicyJson.Array(Rules.Select(rule => PolicyJson.Rule(shuffler, rule))),
        ];
        if (AuditMode is { } audit)
        {
            members.Add("\"Enforcement\":" + PolicyJson.Object(shuffler, [$"\"AuditMode\":{(audit ? "true" : "false")}"]));
        }

        return PolicyJson.Object(shuffler, members);
    }

    /// <summary>Reads the policy, failing when the generator wrote an invalid document.</summary>
    internal Policy Parse(Shuffler? shuffler = null)
    {
        string text = ToJson(shuffler);
        PolicyReadResult result = PolicyReader.Read(Encoding.UTF8.GetBytes(text));
        Assert.True(result.IsValid, $"generated policy is invalid: {string.Join(", ", result.Errors)}\n{text}");
        return result.Policy;
    }

    /// <summary>Returns a copy with every list, the rule list included, in another order.</summary>
    internal GenPolicy Reordered(Shuffler shuffler) => this with
    {
        TrustedSources = shuffler.Shuffled(TrustedSources),
        Rules = [.. shuffler.Shuffled(Rules).Select(rule => rule with
        {
            Select = ReorderedSelection(shuffler, rule.Select),
            Except = shuffler.Shuffled([.. rule.Except.Select(except => ReorderedSelection(shuffler, except))]),
            OptIns = shuffler.Shuffled([.. rule.OptIns.Select(optIn => optIn with
            {
                Patterns = shuffler.Shuffled(optIn.Patterns),
                Except = shuffler.Shuffled(optIn.Except),
            })]),
        })],
    };

    private static GenSelection ReorderedSelection(Shuffler shuffler, GenSelection selection) => selection with
    {
        Operations = selection.Operations is { } operations ? shuffler.Shuffled(operations) : null,
        Sources = selection.Sources is { } sources ? shuffler.Shuffled(sources) : null,
        Packages = selection.Packages is { } packages ? shuffler.Shuffled(packages) : null,
        Scopes = selection.Scopes is { } scopes ? shuffler.Shuffled(scopes) : null,
        Architectures = selection.Architectures is { } architectures ? shuffler.Shuffled(architectures) : null,
    };
}

/// <summary>Reorders lists with a deterministic generator seeded by a number, so that a failing case replays from its inputs.</summary>
internal sealed class Shuffler(ulong seed)
{
    private ulong _state = seed | 1;

    internal T[] Shuffled<T>(IEnumerable<T> items)
    {
        T[] copy = [.. items];
        for (int idx = copy.Length - 1; idx >= 1; idx--)
        {
            int other = (int)(Next() % (ulong)(idx + 1));
            (copy[idx], copy[other]) = (copy[other], copy[idx]);
        }

        return copy;
    }

    private ulong Next()
    {
        // xorshift64
        _state ^= _state << 13;
        _state ^= _state >> 7;
        _state ^= _state << 17;
        return _state;
    }
}

/// <summary>Writes the models of <see cref="GenPolicy"/> as JSON text.</summary>
internal static class PolicyJson
{
    internal static string Object(Shuffler? shuffler, IEnumerable<string> members)
        => "{" + string.Join(',', shuffler is null ? members : shuffler.Shuffled(members)) + "}";

    internal static string Array(IEnumerable<string> items) => "[" + string.Join(',', items) + "]";

    internal static string Text(string text)
        => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    internal static string Selector(Shuffler? shuffler, GenSelector selector) => Object(
        shuffler,
        [$"\"Manager\":\"{selector.Manager}\"", selector.Source is { } source ? "\"Source\":" + Text(source) : "\"AnySource\":true"]);

    internal static string Rule(Shuffler? shuffler, GenRule rule)
    {
        List<string> members =
        [
            $"\"Id\":\"{rule.Id}\"",
            $"\"Decision\":\"{(rule.Deny ? "Deny" : "Allow")}\"",
            "\"Select\":" + Selection(shuffler, rule.Select),
        ];
        if (rule.Enabled is { } enabled)
        {
            members.Add($"\"Enabled\":{(enabled ? "true" : "false")}");
        }

        if (rule.Reason is { } reason)
        {
            members.Add("\"Reason\":" + Text(reason));
        }

        if (rule.Except.Length > 0)
        {
            members.Add("\"Except\":" + Array(rule.Except.Select(except => Selection(shuffler, except))));
        }

        if (rule.OptIns.Length > 0)
        {
            string key = rule.Deny ? "Forbids" : "Grants";
            members.Add($"\"{key}\":" + Object(shuffler, rule.OptIns.Select(optIn => $"\"{optIn.Name}\":" + OptIn(shuffler, optIn))));
        }

        return Object(shuffler, members);
    }

    private static string OptIn(Shuffler? shuffler, GenOptIn optIn)
    {
        List<string> members = [];
        if (optIn.Patterns.Length > 0)
        {
            members.Add("\"Patterns\":" + Array(optIn.Patterns.Select(Text)));
            if (optIn.Except.Length > 0)
            {
                members.Add("\"Except\":" + Array(optIn.Except.Select(Text)));
            }
        }

        return Object(shuffler, members);
    }

    private static string Selection(Shuffler? shuffler, GenSelection selection)
    {
        List<string> members = [];
        void Strings(string key, string[]? values)
        {
            if (values is not null)
            {
                members.Add($"\"{key}\":" + Array(values.Select(Text)));
            }
        }

        Strings("Operations", selection.Operations);
        Strings("Packages", selection.Packages);
        Strings("Scopes", selection.Scopes);
        Strings("Architectures", selection.Architectures);
        if (selection.Sources is { } sources)
        {
            members.Add("\"Sources\":" + Array(sources.Select(source => Selector(shuffler, source))));
        }

        if (selection.Version is { } version)
        {
            List<string> fields = [];
            if (version.Minimum is not null)
            {
                fields.Add("\"Minimum\":" + Text(version.Minimum));
            }

            if (version.Maximum is not null)
            {
                fields.Add("\"Maximum\":" + Text(version.Maximum));
            }

            if (version.ExcludePrerelease)
            {
                fields.Add("\"Prerelease\":\"Exclude\"");
            }

            members.Add("\"Version\":" + Object(shuffler, fields));
        }

        if (selection.Elevation is not null)
        {
            members.Add($"\"Elevation\":\"{selection.Elevation}\"");
        }

        return Object(shuffler, members);
    }
}