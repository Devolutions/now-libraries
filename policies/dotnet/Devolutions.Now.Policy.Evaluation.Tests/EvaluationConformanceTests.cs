using System.Globalization;
using System.Text.Json;

using Xunit;
using Xunit.Abstractions;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class EvaluationConformanceTests(ITestOutputHelper output)
{
    // oracle: the case files of policies/test-data/policy-conformance/evaluation, each citing its contract section.
    [Fact]
    public void EvaluationCasesPass() => RunSuite();

    // oracle: contract policies/CONTRACT.policy.md §text-comparison; no comparison depends on the current culture, so a culture with its own casing and ordering rules decides every case alike.
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("lt-LT")]
    public void EvaluationCasesPassInAnotherCulture(string culture)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            RunSuite();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // oracle: policies/test-data/policy-conformance/README.md, "Request": a request that is not well-formed is rejected, never evaluated.
    [Fact]
    public void RunnerRejectsRequestThatIsNotWellFormed()
    {
        const string Case = """
            {"name": "bad-request", "oracle": "contract policies/CONTRACT.wire.md §package-request",
             "request": {"Operation": "Install", "Manager": "Winget", "Source": {"Name": "winget"}, "Package": {"Id": "Contoso.Tool", "Version": "1.2.3"}, "Scope": "Machine", "Elevation": "NonElevated"},
             "expect": {"outcome": "Deny", "check": "UnreadableRequest", "rules": [], "optIns": [], "audited": false}}
            """;
        const string File = """
            {"policy": {"PolicyFormatVersion": "2.0.0", "Metadata": {"Id": "t", "Publisher": "t", "Revision": 1, "PublishedAt": "2026-01-01T00:00:00Z"}, "TrustedSources": [], "Rules": []},
             "time": "2026-06-01T00:00:00Z"}
            """;

        using JsonDocument file = JsonDocument.Parse(File);
        using JsonDocument testCase = JsonDocument.Parse(Case);

        string? failure = new EvaluationRunner().Run(file.RootElement, testCase.RootElement);

        Assert.NotNull(failure);
        Assert.StartsWith("request not well-formed", failure, StringComparison.Ordinal);
    }

    private void RunSuite()
    {
        EvaluationRunner runner = new();
        SuiteKind kind = new("evaluation", ["policy", "time", "cases"], ["policy", "time", "request", "expect"], runner.Run);

        ConformanceSuite suite = new();
        suite.Run(ConformanceSuite.FindRoot(), kind);

        output.WriteLine($"{suite.Count} evaluation cases run");

        Assert.True(
            suite.Failures.Count == 0,
            $"{suite.Failures.Count} conformance failures ({suite.Count} cases run):\n- {string.Join("\n- ", suite.Failures)}");
    }

    /// <summary>Runs evaluation cases: reads the policy, maps the request strictly, evaluates, and compares the five values of the decision.</summary>
    private sealed class EvaluationRunner
    {
        private static readonly string[] OptInKeys = ["Interactive", "SkipHashCheck", "CustomInstallLocation", "CustomParameters", "InstallerArguments", "PrePostCommands", "KillBeforeOperation", "UninstallPrevious", "NoUpgrade"];

        private readonly Dictionary<string, Policy> _policies = new(StringComparer.Ordinal);

        internal string? Run(JsonElement file, JsonElement testCase)
        {
            Policy policy = ReadPolicy(Pick(file, testCase, "policy"));

            string timeText = ConformanceSuite.StringMember(testCase, "time") ?? ConformanceSuite.StringMember(file, "time") ?? throw new InvalidOperationException("no `time`");
            if (!Timestamp.TryParse(timeText, out Timestamp time))
            {
                return $"`time` is not a timestamp: {timeText}";
            }

            if (!testCase.TryGetProperty("request", out JsonElement requestElement))
            {
                return "no `request`";
            }

            if (!testCase.TryGetProperty("expect", out JsonElement expectElement))
            {
                return "no `expect`";
            }

            string expected = FormatExpected(expectElement);

            PackageRequest request;
            try
            {
                request = MapRequest(requestElement);
            }
            catch (InvalidOperationException exception)
            {
                return "request not well-formed: " + exception.Message;
            }

            Decision actual;
            try
            {
                actual = PolicyEvaluator.Evaluate(policy, request, time);
            }
            catch (BadRequestException exception)
            {
                return "request not well-formed: " + exception.Message;
            }

            string observed = Format(actual);
            return observed == expected ? null : $"expected {expected}, got {observed}";
        }

        private static string Format(Decision decision)
            => $"{decision.Outcome} {decision.Check} rules=[{string.Join(", ", decision.Rules.Select(static rule => rule.Reason is null ? $"{rule.Id}" : $"{rule.Id} ({Quote(rule.Reason)})"))}] optIns=[{string.Join(", ", decision.OptIns)}] audited={decision.Audited}";

        private static string Quote(string text) => JsonSerializer.Serialize(text);

        private static string FormatExpected(JsonElement expect)
        {
            JsonElement.ObjectEnumerator members = Members(expect, "expect", ["outcome", "check", "rules", "optIns", "audited"], ["outcome", "check", "rules", "optIns", "audited"]);
            Dictionary<string, JsonElement> values = members.ToDictionary(static p => p.Name, static p => p.Value);

            string outcome = RequiredEnum<Outcome>(values["outcome"], "outcome").ToString();
            string check = RequiredEnum<Check>(values["check"], "check").ToString();
            List<string> rules = [];
            foreach (JsonElement rule in List(values["rules"], "rules"))
            {
                Dictionary<string, JsonElement> fields = Members(rule, "rules entry", ["id", "reason"], ["id"]).ToDictionary(static p => p.Name, static p => p.Value);
                string id = RequiredString(fields["id"], "id");
                rules.Add(fields.TryGetValue("reason", out JsonElement reason) ? $"{id} ({Quote(RequiredString(reason, "reason"))})" : id);
            }

            IEnumerable<string> optIns = List(values["optIns"], "optIns").Select(static element => RequiredEnum<OptIn>(element, "optIns entry").ToString());
            bool audited = values["audited"].ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new InvalidOperationException("`audited` is not a boolean"),
            };

            return $"{outcome} {check} rules=[{string.Join(", ", rules)}] optIns=[{string.Join(", ", optIns)}] audited={audited}";
        }

        private static JsonElement Pick(JsonElement file, JsonElement testCase, string key)
        {
            if (testCase.TryGetProperty(key, out JsonElement value) || file.TryGetProperty(key, out value))
            {
                return value;
            }

            throw new InvalidOperationException($"no `{key}` in the case or its file");
        }

        private Policy ReadPolicy(JsonElement policy)
        {
            string text = policy.GetRawText();
            if (!_policies.TryGetValue(text, out Policy? cached))
            {
                PolicyReadResult result = PolicyReader.Read(ConformanceSuite.Utf8(text));
                if (!result.IsValid)
                {
                    throw new InvalidOperationException($"the policy is not valid: {string.Join(", ", result.Errors)}");
                }

                cached = result.Policy;
                _policies.Add(text, cached);
            }

            return cached;
        }

        /// <summary>Maps the JSON request strictly: an unknown member, a missing required member, a value of the wrong type or outside its domain fails the case.</summary>
        private static PackageRequest MapRequest(JsonElement request)
        {
            Dictionary<string, JsonElement> members = Members(request, "request", ["Operation", "Manager", "Source", "Package", "Scope", "Elevation", "OptIns"], ["Operation", "Manager", "Source", "Package", "Elevation"])
                .ToDictionary(static p => p.Name, static p => p.Value);
            Dictionary<string, JsonElement> source = Members(members["Source"], "Source", ["Name"], ["Name"]).ToDictionary(static p => p.Name, static p => p.Value);
            Dictionary<string, JsonElement> package = Members(members["Package"], "Package", ["Id", "Version", "Architecture"], ["Id"]).ToDictionary(static p => p.Name, static p => p.Value);

            PackageRequest mapped = new(
                RequiredEnum<Operation>(members["Operation"], "Operation"),
                RequiredEnum<Manager>(members["Manager"], "Manager"),
                new RequestSource(RequiredString(source["Name"], "Source.Name")),
                new RequestPackage(
                    RequiredString(package["Id"], "Package.Id"),
                    package.TryGetValue("Version", out JsonElement version) ? RequiredString(version, "Package.Version") : null,
                    package.TryGetValue("Architecture", out JsonElement architecture) ? RequiredEnum<Architecture>(architecture, "Package.Architecture") : null),
                members.TryGetValue("Scope", out JsonElement scope) ? RequiredEnum<Scope>(scope, "Scope") : null,
                RequiredEnum<Elevation>(members["Elevation"], "Elevation"),
                members.TryGetValue("OptIns", out JsonElement optIns) ? MapOptIns(optIns) : null);

            // The library's own check decides the rest: lengths, character sets, list sizes and the contradiction of Scope and Elevation.
            return PolicyEvaluator.IsWellFormed(mapped) ? mapped : throw new InvalidOperationException("the library finds a defect in it");
        }

        private static RequestOptIns MapOptIns(JsonElement optIns)
        {
            Dictionary<string, JsonElement> keys = Members(optIns, "OptIns", OptInKeys, []).ToDictionary(static p => p.Name, static p => p.Value);

            // A key without a value is present as `{}`.
            bool Flag(string key)
            {
                if (!keys.TryGetValue(key, out JsonElement value))
                {
                    return false;
                }

                _ = Members(value, key, [], []).Count();
                return true;
            }

            Dictionary<string, JsonElement> Valued(string key, string[] known, string[] required)
                => Members(keys[key], key, known, required).ToDictionary(static p => p.Name, static p => p.Value);

            RequestOptIns mapped = new()
            {
                Interactive = Flag("Interactive"),
                SkipHashCheck = Flag("SkipHashCheck"),
                UninstallPrevious = Flag("UninstallPrevious"),
                NoUpgrade = Flag("NoUpgrade"),
            };

            if (keys.ContainsKey("CustomInstallLocation"))
            {
                mapped = mapped with { CustomInstallLocation = new CustomInstallLocation(RequiredString(Valued("CustomInstallLocation", ["Path"], ["Path"])["Path"], "Path")) };
            }

            if (keys.ContainsKey("CustomParameters"))
            {
                mapped = mapped with { CustomParameters = new CustomParameters([.. List(Valued("CustomParameters", ["Values"], ["Values"])["Values"], "Values").Select(static v => RequiredString(v, "Values entry"))]) };
            }

            if (keys.ContainsKey("InstallerArguments"))
            {
                Dictionary<string, JsonElement> fields = Valued("InstallerArguments", ["Arguments", "Mode"], ["Arguments", "Mode"]);
                mapped = mapped with { InstallerArguments = new InstallerArguments(RequiredString(fields["Arguments"], "Arguments"), RequiredEnum<InstallerArgumentsMode>(fields["Mode"], "Mode")) };
            }

            if (keys.ContainsKey("PrePostCommands"))
            {
                Dictionary<string, JsonElement> fields = Valued("PrePostCommands", ["Pre", "Post"], []);
                mapped = mapped with
                {
                    PrePostCommands = new PrePostCommands(
                        fields.TryGetValue("Pre", out JsonElement pre) ? RequiredString(pre, "Pre") : null,
                        fields.TryGetValue("Post", out JsonElement post) ? RequiredString(post, "Post") : null),
                };
            }

            if (keys.ContainsKey("KillBeforeOperation"))
            {
                mapped = mapped with { KillBeforeOperation = new KillBeforeOperation([.. List(Valued("KillBeforeOperation", ["Processes"], ["Processes"])["Processes"], "Processes").Select(static v => RequiredString(v, "Processes entry"))]) };
            }

            return mapped;
        }

        /// <summary>Returns the members of <paramref name="element"/>, which must be an object that has no member outside <paramref name="known"/>, none twice, and every member of <paramref name="required"/>.</summary>
        private static JsonElement.ObjectEnumerator Members(JsonElement element, string part, string[] known, string[] required)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException($"`{part}` is not an object");
            }

            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (Array.IndexOf(known, property.Name) < 0)
                {
                    throw new InvalidOperationException($"unknown member `{property.Name}` in `{part}`");
                }

                if (!seen.Add(property.Name))
                {
                    throw new InvalidOperationException($"`{part}` repeats the member `{property.Name}`");
                }
            }

            string? missing = required.FirstOrDefault(key => !seen.Contains(key));
            return missing is null ? element.EnumerateObject() : throw new InvalidOperationException($"no `{missing}` in `{part}`");
        }

        private static IEnumerable<JsonElement> List(JsonElement element, string part)
            => element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : throw new InvalidOperationException($"`{part}` is not a list");

        private static string RequiredString(JsonElement element, string part)
            => element.ValueKind == JsonValueKind.String ? element.GetString()! : throw new InvalidOperationException($"`{part}` is not a string");

        private static T RequiredEnum<T>(JsonElement element, string part)
            where T : struct, Enum
            => ClosedSet.TryParse(RequiredString(element, part), out T value)
                ? value
                : throw new InvalidOperationException($"`{part}` has the value `{element.GetString()}`, which the contract does not define");
    }
}