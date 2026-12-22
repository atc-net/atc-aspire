namespace Atc.Aspire.Testing.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public sealed class AspireIntegrationTestFixtureTests : IAsyncLifetime
{
    private const string PersistentContainerName = "atc-aspire-testing-persistent";
    private const string DataVolumeName = "atc-aspire-testing-data";
    private const string SharedVolumeName = "atc-aspire-testing-shared";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    public async ValueTask InitializeAsync()
        => await RemoveAppHostStorageAsync();

    public async ValueTask DisposeAsync()
        => await RemoveAppHostStorageAsync();

    [Fact]
    public async Task Fixture_KeepsOffTheContainersAndVolumesOfTheAppHost()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new AspireIntegrationTestFixture<Projects.Atc_Aspire_Testing_Tests_AppHost>();
        string[] containerIds;
        string[] volumeNames;

        // Act
        try
        {
            await fixture.InitializeAsync();

            var persistent = await InspectAsync(fixture, "persistent", cancellationToken);
            var sharedWriter = await InspectAsync(fixture, "shared-writer", cancellationToken);
            var sharedReader = await InspectAsync(fixture, "shared-reader", cancellationToken);

            containerIds = [GetId(persistent), GetId(sharedWriter), GetId(sharedReader)];
            volumeNames = [GetVolumeName(persistent, "/data"), GetVolumeName(sharedWriter, "/shared")];

            // Assert: while the application runs
            persistent.GetProperty("Name").GetString().Should().NotBe("/" + PersistentContainerName);
            volumeNames.Should().NotContain([DataVolumeName, SharedVolumeName]);
            GetVolumeName(sharedReader, "/shared").Should().Be(volumeNames[1], "the containers share the volume in the AppHost");
            (await ContainerCli.VolumeExistsAsync(DataVolumeName, cancellationToken)).Should().BeFalse();
            (await ContainerCli.VolumeExistsAsync(SharedVolumeName, cancellationToken)).Should().BeFalse();
        }
        finally
        {
            await fixture.DisposeAsync();
        }

        // Assert: after the application stopped
        foreach (var containerId in containerIds)
        {
            (await ContainerCli.ContainerExistsAsync(containerId, cancellationToken)).Should().BeFalse("the containers are removed");
        }

        foreach (var volumeName in volumeNames)
        {
            (await ContainerCli.VolumeExistsAsync(volumeName, cancellationToken)).Should().BeFalse("the volume '{0}' is removed", volumeName);
        }
    }

    [Fact]
    public async Task Fixture_KeepsTheDataOfAContainerThatIsRestarted()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = new AspireIntegrationTestFixture<Projects.Atc_Aspire_Testing_Tests_AppHost>();
        await fixture.InitializeAsync();
        var original = await InspectAsync(fixture, "persistent", cancellationToken);

        // Act
        var restart = await fixture.App.Services
            .GetRequiredService<ResourceCommandService>()
            .ExecuteCommandAsync("persistent", KnownResourceCommands.RestartCommand, cancellationToken);
        var restarted = await InspectAsync(fixture, "persistent", cancellationToken, previousContainerId: GetId(original));

        // Assert: Aspire restarts a container by making a new one
        restart.Success.Should().BeTrue();
        GetId(restarted).Should().NotBe(GetId(original));
        GetVolumeName(restarted, "/data").Should().Be(GetVolumeName(original, "/data"));
    }

    [Fact]
    public async Task Fixture_IsolatesTheResourcesAnOverrideAdds()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = new ConfiguredFixture();

        // Act
        await fixture.InitializeAsync();

        // Assert
        fixture.ResourceCountInConfigureBuilder.Should().Be(0);
        fixture.App.Services.GetRequiredService<IConfiguration>()["Parameters:api-key"].Should().Be("test-key");
        fixture.App.Services.GetRequiredService<DistributedApplicationModel>().Resources
            .Should().NotContain(x => x.Name == "shared-reader");

        var added = await InspectAsync(fixture, "added", cancellationToken);
        added.GetProperty("Name").GetString().Should().NotBe("/" + PersistentContainerName);
        GetVolumeName(added, "/data").Should().NotBe(DataVolumeName);
    }

    private static async Task<JsonElement> InspectAsync(
        AspireIntegrationTestFixture<Projects.Atc_Aspire_Testing_Tests_AppHost> fixture,
        string resourceName,
        CancellationToken cancellationToken,
        string? previousContainerId = null)
    {
        var running = await fixture.ResourceNotificationService
            .WaitForResourceAsync(
                resourceName,
                x => x.Snapshot.State?.Text == KnownResourceStates.Running && GetContainerId(x) is { } id && id != previousContainerId,
                cancellationToken)
            .WaitAsync(Timeout, cancellationToken);

        return await ContainerCli.InspectContainerAsync(GetContainerId(running), cancellationToken);
    }

    private static string? GetContainerId(ResourceEvent resourceEvent)
        => resourceEvent.Snapshot.Properties.FirstOrDefault(x => x.Name == "container.id")?.Value as string;

    private static string GetId(JsonElement container)
        => container.GetProperty("Id").GetString();

    private static string GetVolumeName(
        JsonElement container,
        string target)
        => container
            .GetProperty("Mounts")
            .EnumerateArray()
            .Single(x => x.GetProperty("Destination").GetString() == target)
            .GetProperty("Name")
            .GetString();

    /// <summary>
    /// Removes what a fixture that does use the AppHost's containers and volumes leaves behind.
    /// </summary>
    private static async Task RemoveAppHostStorageAsync()
    {
        await ContainerCli.RemoveContainerAsync(PersistentContainerName, CancellationToken.None);
        await ContainerCli.RemoveVolumeAsync(DataVolumeName, CancellationToken.None);
        await ContainerCli.RemoveVolumeAsync(SharedVolumeName, CancellationToken.None);
    }

    private sealed class ConfiguredFixture : AspireIntegrationTestFixture<Projects.Atc_Aspire_Testing_Tests_AppHost>
    {
        public int? ResourceCountInConfigureBuilder { get; private set; }

        protected override void ConfigureBuilder(
            DistributedApplicationBuilder applicationBuilder)
        {
            ResourceCountInConfigureBuilder = applicationBuilder.Resources.Count;
            applicationBuilder.Configuration["Parameters:api-key"] = "test-key";
        }

        protected override void ConfigureResources(
            DistributedApplicationBuilder applicationBuilder)
        {
            applicationBuilder.Resources.Remove(applicationBuilder.Resources.Single(x => x.Name == "shared-reader"));

            // Replaces the AppHost's container with one that has the same name, volume and lifetime.
            applicationBuilder.Resources.Remove(applicationBuilder.Resources.Single(x => x.Name == "persistent"));
            applicationBuilder
                .AddContainer("added", "mcr.microsoft.com/azurelinux/base/core", "3.0")
                .WithEntrypoint("/bin/sh")
                .WithArgs("-c", "trap 'exit 0' TERM; sleep infinity & wait")
                .WithContainerName(PersistentContainerName)
                .WithVolume(DataVolumeName, "/data")
                .WithLifetime(ContainerLifetime.Persistent);
        }
    }
}