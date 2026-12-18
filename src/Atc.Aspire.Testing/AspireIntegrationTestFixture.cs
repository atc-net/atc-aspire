namespace Atc.Aspire.Testing;

/// <summary>
/// An xunit class or collection fixture that builds and starts an AppHost, with the AppHost's and its resources'
/// logs in the running test's output, and stops it when the tests are done.
/// </summary>
/// <typeparam name="TEntryPoint">The AppHost's <c>Projects</c> type, e.g. <c>Projects.MyApp_AppHost</c>.</typeparam>
public sealed class AspireIntegrationTestFixture<TEntryPoint>() : DistributedApplicationFactory(typeof(TEntryPoint), []), IAsyncLifetime
    where TEntryPoint : class
{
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

    protected override void OnBuilt(DistributedApplication application)
    {
        App = application;
        base.OnBuilt(application);
    }

    protected override void OnBuilderCreated(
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

        base.OnBuilderCreated(applicationBuilder);
    }

    /// <summary>
    /// Stops the application and disposes it. Errors while stopping are ignored, so they don't fail the tests that
    /// already ran.
    /// </summary>
    /// <returns>A task that completes when the application is disposed.</returns>
    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        catch (Exception)
        {
            // Ignore exceptions during disposal
        }
    }

    /// <summary>
    /// Builds and starts the application before the first test runs; it fails if the start takes more than 10 minutes.
    /// </summary>
    /// <returns>A task that completes when the application has started.</returns>
    public async ValueTask InitializeAsync()
        => await StartAsync().WaitAsync(TimeSpan.FromMinutes(10));
}