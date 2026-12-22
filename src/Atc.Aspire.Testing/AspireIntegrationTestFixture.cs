#pragma warning disable ASPIRECONTAINERRUNTIME001 // Experimental, but the only way to get the container runtime Aspire detected
namespace Atc.Aspire.Testing;

/// <summary>
/// An xunit class or collection fixture that builds and starts an AppHost, with the AppHost's and its resources'
/// logs in the running test's output, and stops it when the tests are done.
/// </summary>
/// <remarks>
/// The AppHost runs with containers and new, empty volumes of its own, also when it sets a persistent lifetime, a
/// container name or a named volume. So the tests can't change or damage the data of the AppHost used for development.
/// To change the AppHost for the tests, derive from the class and override <see cref="ConfigureBuilder"/> or
/// <see cref="ConfigureResources"/>.
/// </remarks>
/// <typeparam name="TEntryPoint">The AppHost's <c>Projects</c> type, e.g. <c>Projects.MyApp_AppHost</c>.</typeparam>
public class AspireIntegrationTestFixture<TEntryPoint>() : DistributedApplicationFactory(typeof(TEntryPoint), []), IAsyncLifetime
    where TEntryPoint : class
{
    private IReadOnlyList<string> createdVolumes = [];

    /// <summary>
    /// Gets the started application's <c>ResourceNotificationService</c>,
    /// e.g. for <c>WaitForResourceHealthyAsync</c>.
    /// </summary>
    public ResourceNotificationService ResourceNotificationService
        => App.Services.GetRequiredService<ResourceNotificationService>();

    /// <summary>
    /// Gets the started application.
    /// </summary>
    public DistributedApplication App { get; private set; } = null!;

    /// <summary>
    /// Override it to change the builder before the AppHost adds its resources, e.g. to set configuration the AppHost
    /// reads, or to add services. The default does nothing.
    /// </summary>
    /// <param name="applicationBuilder">The AppHost's builder, which has no resources yet.</param>
    protected virtual void ConfigureBuilder(
        DistributedApplicationBuilder applicationBuilder)
    {
    }

    /// <summary>
    /// Override it to change, add or remove resources after the AppHost has added its own. The default does nothing.
    /// </summary>
    /// <remarks>
    /// The fixture isolates the resources after this, so a resource that is added or changed here is isolated too.
    /// </remarks>
    /// <param name="applicationBuilder">The AppHost's builder, with the AppHost's resources.</param>
    protected virtual void ConfigureResources(
        DistributedApplicationBuilder applicationBuilder)
    {
    }

    /// <summary>
    /// Adds the logging to the test output, and calls <see cref="ConfigureBuilder"/>.
    /// </summary>
    /// <remarks>
    /// Sealed, as are <see cref="OnBuilding"/> and <see cref="OnBuilt"/>: an override that doesn't call the base method
    /// would lose the logging, the isolation or <see cref="App"/> without a warning.
    /// </remarks>
    /// <param name="applicationBuilder">The AppHost's builder.</param>
    protected sealed override void OnBuilderCreated(
        DistributedApplicationBuilder applicationBuilder)
    {
        ArgumentNullException.ThrowIfNull(applicationBuilder);

        // No HttpClient resilience handler: it would retry the test's own requests, health checks included,
        // and hide a failing resource behind the retries.
        applicationBuilder.Services.AddLogging(builder =>
        {
            builder.AddXUnit();

            builder.SetMinimumLevel(Environment.GetEnvironmentVariable("RUNNER_DEBUG") == "1"
                ? LogLevel.Trace
                : LogLevel.Information);
        });

        ConfigureBuilder(applicationBuilder);
    }

    /// <summary>
    /// Calls <see cref="ConfigureResources"/>, and then isolates the resources.
    /// </summary>
    /// <param name="applicationBuilder">The AppHost's builder.</param>
    protected sealed override void OnBuilding(
        DistributedApplicationBuilder applicationBuilder)
    {
        ArgumentNullException.ThrowIfNull(applicationBuilder);

        ConfigureResources(applicationBuilder);

        // After every change to the resources that is made before the application is built.
        ResourceIsolation.IsolateContainers(applicationBuilder.Resources);
        createdVolumes = ResourceIsolation.IsolateVolumes(
            applicationBuilder.Resources,
            $"{RandomNumberGenerator.GetInt32(int.MaxValue):x8}");
    }

    protected sealed override void OnBuilt(DistributedApplication application)
        => App = application;

    /// <summary>
    /// Stops the application, disposes it and removes the volumes it created. Errors while stopping are ignored, so
    /// they don't fail the tests that already ran.
    /// </summary>
    /// <returns>A task that completes when the application is disposed.</returns>
    public override async ValueTask DisposeAsync()
    {
        var volumes = createdVolumes;
        createdVolumes = [];

        // Before the application and its services are disposed.
        var containerRuntime = volumes.Count > 0
            ? await GetContainerRuntimeExecutableAsync()
            : null;

        try
        {
            await base.DisposeAsync();
        }
        catch (Exception)
        {
            // Ignore exceptions during disposal
        }

        if (containerRuntime is not null)
        {
            await RemoveVolumesAsync(containerRuntime, volumes);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Builds and starts the application before the first test runs; it fails if the start takes more than 10 minutes.
    /// </summary>
    /// <returns>A task that completes when the application has started.</returns>
    public async ValueTask InitializeAsync()
        => await StartAsync().WaitAsync(TimeSpan.FromMinutes(10));

    private static async Task RemoveVolumesAsync(
        string containerRuntime,
        IReadOnlyList<string> volumes)
    {
        try
        {
            using var timeout = new CancellationTokenSource(ContainerVolumeRemover.Timeout);
            await ContainerVolumeRemover.RemoveAsync(containerRuntime, volumes, timeout.Token);
        }
        catch (Exception)
        {
            // Ignore exceptions during disposal
        }
    }

    /// <summary>
    /// Gets the executable of the container runtime the application uses, e.g. <c>docker</c> or <c>podman</c>.
    /// </summary>
    /// <returns>The executable; or <see langword="null"/> when the application wasn't built, so it has no volumes.</returns>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The executables have lowercase names.")]
    private async Task<string?> GetContainerRuntimeExecutableAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(ContainerVolumeRemover.Timeout);

            var containerRuntime = await App.Services
                .GetRequiredService<IContainerRuntimeResolver>()
                .ResolveAsync(timeout.Token);

            return containerRuntime.Name.ToLowerInvariant();
        }
        catch (Exception)
        {
            // Ignore exceptions during disposal
            return null;
        }
    }
}