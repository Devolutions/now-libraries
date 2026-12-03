using Xunit;

namespace Devolutions.Now.Policy.Evaluation.Tests;

public sealed class RequestReaderTests
{
    // oracle: contract policies/CONTRACT.policy.md §managers: the source of an Uninstall is unknown under every manager, and the source of an Install or Update is its Source.Name.
    // A valid policy names a source only in a selection without Uninstall, so no evaluation shows this value, and the suite cannot reach it.
    [Theory]
    [InlineData(Operation.Install, "winget")]
    [InlineData(Operation.Update, "winget")]
    [InlineData(Operation.Uninstall, null)]
    public void SourceIsUnknownForAnUninstallOnly(Operation operation, string? expected)
    {
        PackageRequest request = new(operation, Manager.Winget, new RequestSource("winget"), new RequestPackage("Contoso.Tool", "1.2.3"), null, Elevation.NonElevated);

        ReadRequest? read = RequestReader.Read(request);

        Assert.NotNull(read);
        Assert.Equal(expected, read.Source);
    }
}