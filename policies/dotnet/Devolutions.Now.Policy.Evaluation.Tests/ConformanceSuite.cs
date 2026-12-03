using System.Text;
using System.Text.Json;

namespace Devolutions.Now.Policy.Evaluation.Tests;

/// <summary>One directory of the suite and what its files and cases may contain.</summary>
/// <param name="Directory">The directory name under the suite root.</param>
/// <param name="FileKeys">The keys a file may carry.</param>
/// <param name="CaseKeys">The keys a case may carry besides the common ones.</param>
/// <param name="RunCase">Runs one case of a file and returns its failure, or null when it passes.</param>
internal sealed record SuiteKind(
    string Directory,
    string[] FileKeys,
    string[] CaseKeys,
    Func<JsonElement, JsonElement, string?> RunCase);

/// <summary>Loads the language-neutral conformance suite in <c>policies/test-data/policy-conformance</c> and runs its cases.</summary>
/// <remarks>
/// The case format is defined by that directory's README.
/// A run fails when a directory is missing, unreadable or has no case, and when a file or case carries a key the README does not define.
/// </remarks>
internal sealed class ConformanceSuite
{
    private static readonly string[] CommonCaseKeys = ["name", "oracle", "note"];

    // A case file nests `document` below the file, `cases` and the case, so the default depth of 64 would reject the deepest documents.
    private static readonly JsonDocumentOptions FileOptions = new() { MaxDepth = 1024 };

    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly List<string> _failures = [];

    /// <summary>Gets the number of cases run.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets one line per failure, naming the case.</summary>
    internal IReadOnlyList<string> Failures => _failures;

    /// <summary>Finds <c>policies/test-data/policy-conformance</c> by walking up from the test assembly's directory to the repository root, the first directory holding <c>.git</c>.</summary>
    /// <remarks>It stops there so that a checkout above this repository never supplies the suite.</remarks>
    internal static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "policies", "test-data", "policy-conformance");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            string git = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                break;
            }
        }

        throw new DirectoryNotFoundException("policies/test-data/policy-conformance is not in the repository above " + AppContext.BaseDirectory);
    }

    /// <summary>Returns the exact text of the member <paramref name="key"/> of <paramref name="element"/>, as written in its file, or null when it is absent.</summary>
    internal static string? RawMember(JsonElement element, string key)
        => element.TryGetProperty(key, out JsonElement value) ? value.GetRawText() : null;

    /// <summary>Returns the string member <paramref name="key"/>, or null when it is absent, or throws when it is not a string.</summary>
    internal static string? StringMember(JsonElement element, string key)
    {
        if (!element.TryGetProperty(key, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : throw new InvalidOperationException($"`{key}` is not a string");
    }

    /// <summary>Runs every case of every <c>*.json</c> file of <paramref name="kind"/>, recording failures.</summary>
    internal void Run(string root, SuiteKind kind)
    {
        string directory = Path.Combine(root, kind.Directory);
        int before = Count;

        if (!Directory.Exists(directory))
        {
            _failures.Add($"{directory}: the directory is missing");
            return;
        }

        string[] paths = Directory.GetFiles(directory, "*.json");
        Array.Sort(paths, StringComparer.Ordinal);
        foreach (string path in paths)
        {
            RunFile(kind, path);
        }

        if (Count == before)
        {
            _failures.Add($"{directory}: the suite has no case");
        }
    }

    private void RunFile(SuiteKind kind, string path)
    {
        using JsonDocument document = ReadFile(path, out string? error);
        if (error is not null)
        {
            _failures.Add($"{path}: {error}");
            return;
        }

        JsonElement file = document.RootElement;
        if (RejectUnknownKeys(file, "the file", kind.FileKeys) is { } unknownFileKey)
        {
            _failures.Add($"{path}: {unknownFileKey}");
        }

        if (!file.TryGetProperty("cases", out JsonElement cases) || cases.ValueKind != JsonValueKind.Array)
        {
            _failures.Add($"{path}: `cases` is missing or is not a list");
            return;
        }

        int index = 0;
        foreach (JsonElement testCase in cases.EnumerateArray())
        {
            Count++;
            string name = testCase.ValueKind == JsonValueKind.Object
                && testCase.TryGetProperty("name", out JsonElement nameElement)
                && nameElement.ValueKind == JsonValueKind.String
                    ? nameElement.GetString()!
                    : $"{path} case {index} (no name)";
            index++;

            string? failure;
            try
            {
                failure = RunOneCase(kind, file, testCase);
            }
            catch (Exception exception) when (exception is InvalidOperationException or FormatException or JsonException)
            {
                failure = exception.Message;
            }

            if (failure is not null)
            {
                _failures.Add($"{name}: {failure}");
            }
        }
    }

    private string? RunOneCase(SuiteKind kind, JsonElement file, JsonElement testCase)
    {
        if (testCase.ValueKind != JsonValueKind.Object)
        {
            return "the case is not an object";
        }

        return RejectUnknownKeys(testCase, "the case", [.. CommonCaseKeys, .. kind.CaseKeys])
            ?? CheckCommonFields(testCase)
            ?? kind.RunCase(file, testCase);
    }

    private static JsonDocument ReadFile(string path, out string? error)
    {
        error = null;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(path), FileOptions);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            error = $"cannot read: {exception.Message}";
            return JsonDocument.Parse("{}");
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            error = "not a JSON object";
        }

        return document;
    }

    /// <summary>Fails on the first key of <paramref name="element"/>, in sorted order, that the README does not define for <paramref name="part"/>.</summary>
    private static string? RejectUnknownKeys(JsonElement element, string part, string[] known)
    {
        string? first = element.EnumerateObject()
            .Select(static property => property.Name)
            .Where(name => Array.IndexOf(known, name) < 0)
            .Order(StringComparer.Ordinal)
            .FirstOrDefault();
        return first is null ? null : $"unknown key `{first}` in {part}";
    }

    private string? CheckCommonFields(JsonElement testCase)
    {
        string name = StringMember(testCase, "name") ?? "";
        if (name.Length == 0)
        {
            return "no `name`";
        }

        if (!_names.Add(name))
        {
            return $"the name `{name}` is not unique across the suite";
        }

        return StringMember(testCase, "oracle") is null ? "no `oracle`" : null;
    }

    /// <summary>Encodes <paramref name="text"/> in UTF-8, as a <c>text</c> input does.</summary>
    internal static byte[] Utf8(string text) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetBytes(text);
}