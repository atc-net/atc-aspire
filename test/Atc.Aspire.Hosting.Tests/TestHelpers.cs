namespace Atc.Aspire.Hosting.Tests;

internal static class TestHelpers
{
    public static async Task<Dictionary<string, string>> GetEnvironmentVariables(
        IResource resource)
    {
        var configuration = await ExecutionConfigurationBuilder
            .Create(resource)
            .WithEnvironmentVariablesConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                NullLogger.Instance,
                TestContext.Current.CancellationToken);

        configuration.Exception.Should().BeNull();
        return configuration.EnvironmentVariables.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
    }
}