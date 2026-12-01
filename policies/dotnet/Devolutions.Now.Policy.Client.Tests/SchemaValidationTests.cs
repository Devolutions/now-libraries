using System.Text.Json.Nodes;

using NJsonSchema;

using Xunit;

namespace Devolutions.Now.Policy.Client.Tests;

/// <summary>
/// Cross-checks that the bundled sample documents validate against their schemas, and that
/// intentionally-invalid fixtures are rejected. Request/response samples validate against
/// the OpenAPI component schemas. Policy document tests live in the dedicated
/// Devolutions.Now.Policy.Model test project.
/// </summary>
public class SchemaValidationTests
{
    [Fact]
    public async Task Broker_api_version_matches_openapi_and_message_versions()
    {
        var openApiVersion = await TestData.OpenApiVersionAsync();

        Assert.Equal(BrokerApi.Version, openApiVersion);
        Assert.Equal(BrokerApi.PackageRequestKind, new PackageRequest().RequestKind);
        Assert.Equal(BrokerApi.Version, new PackageRequest().RequestVersion);
        Assert.Equal(BrokerApi.StatusRequestKind, new StatusRequest().RequestKind);
        Assert.Equal(BrokerApi.Version, new StatusRequest().RequestVersion);
        Assert.Equal(BrokerApi.EvaluationResponseKind, new EvaluationResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new EvaluationResponse().ResponseVersion);
        Assert.Equal(BrokerApi.ExecutionResponseKind, new ExecutionResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new ExecutionResponse().ResponseVersion);
        Assert.Equal(BrokerApi.StatusResponseKind, new StatusResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new StatusResponse().ResponseVersion);
        Assert.Equal(BrokerApi.HealthResponseKind, new HealthResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new HealthResponse().ResponseVersion);
        Assert.Equal(BrokerApi.CapabilitiesResponseKind, new CapabilitiesResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new CapabilitiesResponse().ResponseVersion);
        Assert.Equal(BrokerApi.PolicyResponseKind, new PolicyResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new PolicyResponse().ResponseVersion);
        Assert.Equal(BrokerApi.ErrorResponseKind, new ErrorResponse().ResponseKind);
        Assert.Equal(BrokerApi.Version, new ErrorResponse().ResponseVersion);
    }

    // oracle: reference policies/rust/now-policy-api/openapi/now-policy-api.yaml
    [Fact]
    public async Task Error_codes_match_the_rust_schema_in_declared_order()
    {
        var schema = await TestData.SchemaAsync("ErrorCode");

        Assert.Equal(schema.Enumeration.Select(value => (string)value!), Enum.GetNames<ErrorCode>());
    }

    [Fact]
    public async Task Policy_management_body_limit_matches_generated_openapi()
    {
        var limits = await TestData.OpenApiPolicyManagementBodyLimitsAsync();

        Assert.Equal(2, limits.Count);
        Assert.All(limits, limit => Assert.Equal(BrokerApi.MaxPolicyManagementBodyBytes, limit));
    }

    [Theory]
    [MemberData(nameof(TestData.RequestSamples), MemberType = typeof(TestData))]
    public async Task Request_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("PackageRequest"));

    [Theory]
    [MemberData(nameof(TestData.StatusRequestSamples), MemberType = typeof(TestData))]
    public async Task Status_request_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("StatusRequest"));

    [Theory]
    [MemberData(nameof(TestData.ResponseSamples), MemberType = typeof(TestData))]
    public async Task Response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("EvaluationResponse"));

    [Theory]
    [MemberData(nameof(TestData.ExecutionResponseSamples), MemberType = typeof(TestData))]
    public async Task Execution_response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("ExecutionResponse"));

    [Theory]
    [MemberData(nameof(TestData.StatusResponseSamples), MemberType = typeof(TestData))]
    public async Task Status_response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("StatusResponse"));

    [Theory]
    [MemberData(nameof(TestData.HealthResponseSamples), MemberType = typeof(TestData))]
    public async Task Health_response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("HealthResponse"));

    [Theory]
    [MemberData(nameof(TestData.CapabilitiesResponseSamples), MemberType = typeof(TestData))]
    public async Task Capabilities_response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("CapabilitiesResponse"));

    [Theory]
    [MemberData(nameof(TestData.PolicyResponseSamples), MemberType = typeof(TestData))]
    public async Task Policy_response_samples_are_schema_valid(string path)
        => await AssertValid(path, await TestData.SchemaAsync("PolicyResponse"));

    [Fact]
    public async Task OpenApi_policy_match_boolean_characteristics_are_optional_nullable_scalars()
    {
        var schema = await TestData.SchemaAsync("PolicyResponse");
        var template = JsonNode.Parse(
            await File.ReadAllTextAsync(
                Path.Combine(TestData.SamplesDir, "responses", "policy.response.json")))!;
        var propertyNames = new[]
        {
            "Interactive",
            "SkipHashCheck",
            "PreRelease",
            "HasCustomParameters",
            "HasCustomInstallLocation",
            "HasPrePostCommands",
            "HasKillBeforeOperation",
            "HasUninstallPrevious",
        };

        foreach (var propertyName in propertyNames)
        {
            foreach (var validValue in new JsonNode?[] { null, false, true })
            {
                var document = template.DeepClone();
                document["Policy"]!["Rules"]![0]!["Match"]![propertyName] = validValue?.DeepClone();
                Assert.Empty(schema.Validate(document.ToJsonString()));
            }

            foreach (var invalidValue in new[] { "[]", "[false]", "[true]", "[false,true]", "\"true\"", "0", "{}" })
            {
                var document = template.DeepClone();
                document["Policy"]!["Rules"]![0]!["Match"]![propertyName] = JsonNode.Parse(invalidValue);
                Assert.NotEmpty(schema.Validate(document.ToJsonString()));
            }

            var omitted = template.DeepClone();
            omitted["Policy"]!["Rules"]![0]!["Match"]!.AsObject().Remove(propertyName);
            Assert.Empty(schema.Validate(omitted.ToJsonString()));
        }
    }

    [Fact]
    public async Task Invalid_request_is_rejected_by_schema()
    {
        var path = Path.Combine(TestData.SamplesDir, "requests", "missing-package-id.request.json");
        Assert.True(File.Exists(path), $"missing invalid fixture: {path}");

        var schema = await TestData.SchemaAsync("PackageRequest");
        var errors = schema.Validate(await File.ReadAllTextAsync(path));

        Assert.True(errors.Count > 0, "expected the empty package id to fail schema validation");
    }

    // oracle: contract Devolutions/devolutions-gateway@9916823b0e9f:crates/agent-channel-proto/CONTRACT.package-management.md §operations
    [Theory]
    [InlineData("Update")]
    [InlineData("Uninstall")]
    public async Task Default_feed_is_schema_valid_without_a_url(string operation)
    {
        var schema = await TestData.SchemaAsync("PackageRequest");
        var request = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(TestData.SamplesDir, "requests", "winget-vscode-install.request.json")))!;
        request["Operation"] = operation;
        request["Source"] = JsonNode.Parse("""{"Name":""}""");

        Assert.Empty(schema.Validate(request.ToJsonString()));
    }

    // oracle: contract Devolutions/devolutions-gateway@9916823b0e9f:crates/agent-channel-proto/CONTRACT.package-management.md §operations
    [Theory]
    [InlineData("Install", null)]
    [InlineData("Update", "https://example.test/feed")]
    [InlineData("Uninstall", "https://example.test/feed")]
    public async Task Empty_feed_is_schema_invalid_for_install_or_with_a_url(string operation, string? url)
    {
        var schema = await TestData.SchemaAsync("PackageRequest");
        var request = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(TestData.SamplesDir, "requests", "winget-vscode-install.request.json")))!;
        request["Operation"] = operation;
        request["Source"] = new JsonObject { ["Name"] = "", ["Url"] = url };

        Assert.NotEmpty(schema.Validate(request.ToJsonString()));
    }

    private static async Task AssertValid(string samplePath, JsonSchema schema)
    {
        var errors = schema.Validate(await File.ReadAllTextAsync(samplePath));

        Assert.True(
            errors.Count == 0,
            $"{Path.GetFileName(samplePath)} failed schema validation:\n" +
            string.Join("\n", errors.Select(e => $"  {e.Kind} at {e.Path}")));
    }
}