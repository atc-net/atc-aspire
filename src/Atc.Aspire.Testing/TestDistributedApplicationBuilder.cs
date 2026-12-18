namespace Atc.Aspire.Testing;

/// <summary>
/// Creates a <see cref="IDistributedApplicationTestingBuilder"/> for building an application inside a test, with
/// random ports, a unique resource name suffix, resources deleted on shutdown and no dashboard.
/// </summary>
/// <remarks>
/// <para>
/// DistributedApplication.CreateBuilder() creates a builder that includes configuration to read from appsettings.json.
/// The builder has a FileSystemWatcher, which can't be cleaned up unless a DistributedApplication is built and disposed.
/// Dispose the builder (<c>await using</c>) to prevent test failures from excessive FileSystemWatcher instances from
/// many tests.
/// </para>
/// <para>
/// <c>TAppHost</c> is the <c>Projects</c> type of an AppHost project the test project references, e.g.
/// <c>Projects.My_AppHost</c>, which Aspire generates in the AppHost assembly. Aspire 13 runs the application with
/// the paths of DCP and the dashboard that the Aspire.AppHost.Sdk writes into an AppHost assembly; only that
/// AppHost's assembly is used, not its resources.
/// </para>
/// </remarks>
public static class TestDistributedApplicationBuilder
{
    /// <summary>
    /// Aspire 13.6's <c>DistributedApplicationTestingBuilder.Create(string[], Action, Assembly)</c>, which is internal.
    /// The public overloads look for the AppHost assembly on the call stack, where a test's AppHost isn't.
    /// Remove with the upgrade to Aspire 17, which finds the AppHost information itself.
    /// </summary>
    private static readonly MethodInfo? CreateWithAppHostAssembly = typeof(DistributedApplicationTestingBuilder).GetMethod(
        nameof(DistributedApplicationTestingBuilder.Create),
        BindingFlags.NonPublic | BindingFlags.Static,
        [typeof(string[]), typeof(Action<DistributedApplicationOptions, HostApplicationBuilderSettings>), typeof(Assembly)]);

    /// <summary>
    /// Creates a builder that runs or publishes the application, without logging to the test output.
    /// </summary>
    /// <typeparam name="TAppHost">The <c>Projects</c> type of an AppHost project the test project references.</typeparam>
    /// <param name="operation">
    /// <see cref="DistributedApplicationOperation.Run"/> to run the application, or
    /// <see cref="DistributedApplicationOperation.Publish"/> to publish its manifest.
    /// </param>
    /// <returns>The builder; dispose it when the test is done.</returns>
    public static IDistributedApplicationTestingBuilder Create<TAppHost>(
        DistributedApplicationOperation operation)
        where TAppHost : class
    {
        var args = operation switch
        {
            DistributedApplicationOperation.Run => (string[])[],
            DistributedApplicationOperation.Publish => ["Publishing:Publisher=manifest"],
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        return Create<TAppHost>(args);
    }

    /// <summary>
    /// Creates a builder, without logging to the test output.
    /// </summary>
    /// <typeparam name="TAppHost">The <c>Projects</c> type of an AppHost project the test project references.</typeparam>
    /// <param name="args">The application's command line arguments.</param>
    /// <returns>The builder; dispose it when the test is done.</returns>
    public static IDistributedApplicationTestingBuilder Create<TAppHost>(
        params string[] args)
        where TAppHost : class
        => CreateCore<TAppHost>(args, configureOptions: null);

    /// <summary>
    /// Creates a builder that logs the AppHost and its resources to the test output.
    /// </summary>
    /// <typeparam name="TAppHost">The <c>Projects</c> type of an AppHost project the test project references.</typeparam>
    /// <param name="testOutputHelper">The test's output.</param>
    /// <param name="args">The application's command line arguments.</param>
    /// <returns>The builder; dispose it when the test is done.</returns>
    public static IDistributedApplicationTestingBuilder Create<TAppHost>(
        ITestOutputHelper testOutputHelper,
        params string[] args)
        where TAppHost : class
        => CreateCore<TAppHost>(args, configureOptions: null, testOutputHelper);

    /// <summary>
    /// Creates a builder with your own <see cref="DistributedApplicationOptions"/>.
    /// </summary>
    /// <typeparam name="TAppHost">The <c>Projects</c> type of an AppHost project the test project references.</typeparam>
    /// <param name="configureOptions">Changes the options, after the builder's own defaults are set.</param>
    /// <param name="testOutputHelper">The test's output, to log the AppHost and its resources to; or <see langword="null"/>.</param>
    /// <returns>The builder; dispose it when the test is done.</returns>
    public static IDistributedApplicationTestingBuilder Create<TAppHost>(
        Action<DistributedApplicationOptions>? configureOptions,
        ITestOutputHelper? testOutputHelper = null)
        where TAppHost : class
        => CreateCore<TAppHost>([], configureOptions, testOutputHelper);

    private static IDistributedApplicationTestingBuilder CreateCore<TAppHost>(
        string[] args,
        Action<DistributedApplicationOptions>? configureOptions,
        ITestOutputHelper? testOutputHelper = null)
        where TAppHost : class
    {
        var appHostAssembly = GetAppHostAssembly(typeof(TAppHost));

        var builder = CreateTestingBuilder(args, Configure, appHostAssembly);

        builder.Services.AddHttpClient();

        if (testOutputHelper is not null)
        {
            WithTestAndResourceLogging(builder, testOutputHelper);
        }

        return builder;

        void Configure(
            DistributedApplicationOptions applicationOptions,
            HostApplicationBuilderSettings hostBuilderOptions)
        {
            hostBuilderOptions.EnvironmentName = Environments.Development;
            applicationOptions.DisableDashboard = true;

            var cfg = hostBuilderOptions.Configuration ??= new ConfigurationManager();

            cfg.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["DcpPublisher:RandomizePorts"] = "true",
                ["DcpPublisher:DeleteResourcesOnShutdown"] = "true",
                ["DcpPublisher:ResourceNameSuffix"] = $"{RandomNumberGenerator.GetInt32(int.MaxValue):x}",

                // Aspire adds a resilience handler to every HttpClient; it retries the test's own requests and hides
                // a failing resource behind the retries. The builder adds a plain HttpClient instead.
                ["ASPIRE_TESTING_DISABLE_HTTP_CLIENT"] = "true",
            });

            configureOptions?.Invoke(applicationOptions);
        }
    }

    [SuppressMessage("Major Code Smell", "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields", Justification = "Aspire 13.6 has no public overload taking the AppHost assembly; see CreateWithAppHostAssembly.")]
    private static IDistributedApplicationTestingBuilder CreateTestingBuilder(
        string[] args,
        Action<DistributedApplicationOptions, HostApplicationBuilderSettings> configureBuilder,
        Assembly appHostAssembly)
    {
        if (CreateWithAppHostAssembly is null)
        {
            throw new InvalidOperationException(
                "This Aspire version has no DistributedApplicationTestingBuilder.Create(string[], Action, Assembly). Update Atc.Aspire.Testing.");
        }

        try
        {
            return (IDistributedApplicationTestingBuilder)CreateWithAppHostAssembly.Invoke(null, [args, configureBuilder, appHostAssembly])!;
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    private static Assembly GetAppHostAssembly(Type appHost)
    {
        var assembly = appHost.Assembly;

        var isAppHost = assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Any(attribute => string.Equals(attribute.Key, "apphostprojectpath", StringComparison.Ordinal));

        return isAppHost
            ? assembly
            : throw new ArgumentException(
                $"'{appHost.FullName}' is not in an AppHost assembly. Use the Projects type of an AppHost project (Aspire.AppHost.Sdk) the test project references.",
                nameof(appHost));
    }

    private static void WithTestAndResourceLogging(
        IDistributedApplicationTestingBuilder builder,
        ITestOutputHelper testOutputHelper)
    {
        // Aspire.Hosting forwards every resource's console log to ILogger itself ({AppHost}.Resources.{resource}),
        // so a forwarder of our own would print every line twice.
        builder.Services.AddLogging(loggingBuilder =>
        {
            loggingBuilder.AddXUnit(testOutputHelper);
            loggingBuilder.AddFilter("Aspire.Hosting", LogLevel.Trace);
            loggingBuilder.AddFilter("Aspire.CommunityToolkit.Hosting", LogLevel.Trace);
        });
    }
}