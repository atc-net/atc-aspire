namespace Aspire.Hosting;

/// <summary>
/// Provides extension methods for adding Kusto to an <see cref="IDistributedApplicationBuilder"/>.
/// </summary>
public static partial class KustoHostingExtensions
{
    [LoggerMessage(Level = LogLevel.Debug, Message = "Creating database '{DatabaseName}'")]
    private static partial void LogCreatingDatabase(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Database '{DatabaseName}' created successfully")]
    private static partial void LogDatabaseCreated(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Executing custom creation script for database '{DatabaseName}'")]
    private static partial void LogExecutingCreationScript(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Completed custom creation script for database '{DatabaseName}'")]
    private static partial void LogCompletedCreationScript(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attached existing database '{DatabaseName}' from the data volume")]
    private static partial void LogAttachedDatabase(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No database '{DatabaseName}' to attach from the data volume: {Reason}")]
    private static partial void LogNoDatabaseToAttach(ILogger logger, string databaseName, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database '{DatabaseName}' already exists")]
    private static partial void LogDatabaseExists(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipped the custom creation script for database '{DatabaseName}': it has already completed")]
    private static partial void LogSkippedCreationScript(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped the custom creation script for database '{DatabaseName}': it has changed since it completed on this database, which is kept. Remove the data volume or the container, or drop the function AtcAspireCreationCompleted(), to run it again")]
    private static partial void LogSkippedChangedCreationScript(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Stopped creating database '{DatabaseName}': the AppHost is stopping")]
    private static partial void LogStoppedCreatingDatabase(ILogger logger, string databaseName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to create database '{DatabaseName}'")]
    private static partial void LogFailedToCreateDatabase(ILogger logger, Exception exception, string databaseName);

    /// <summary>
    /// Adds a Kustainer (Kusto emulator) resource to the application model.
    /// </summary>
    /// <param name="builder">The <see cref="IDistributedApplicationBuilder"/> to add the emulator resource to.</param>
    /// <param name="name">The name of the resource.</param>
    /// <param name="httpPort">The HTTP port number for the Kusto emulator container.</param>
    /// <returns>A reference to the <see cref="IResourceBuilder{T}"/>.</returns>
    public static IResourceBuilder<KustoContainerResource> AddKustainer(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name = "kusto-emulator",
        int? httpPort = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return builder.AddKustainer(name, KustoContainerImageType.MarinerLinux, httpPort);
    }

    /// <summary>
    /// Adds a Kustainer (Kusto emulator) resource to the application model.
    /// </summary>
    /// <param name="builder">The <see cref="IDistributedApplicationBuilder"/> to add the emulator resource to.</param>
    /// <param name="name">The name of the resource.</param>
    /// <param name="imageType">The <see cref="KustoContainerImageType"/> to specify the container image.</param>
    /// <param name="httpPort">The HTTP port number for the Kusto emulator container.</param>
    /// <returns>A reference to the <see cref="IResourceBuilder{T}"/>.</returns>
    public static IResourceBuilder<KustoContainerResource> AddKustainer(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        KustoContainerImageType imageType,
        int? httpPort = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var resource = new KustoContainerResource(name);

        var (image, tag) = GetImageAndTag(imageType);

        var resourceBuilder = builder.AddResource(resource)
            .WithImage(image)
            .WithImageTag(tag)
            .WithImageRegistry(KustoContainerImageTags.Registry)
            .WithHttpEndpoint(
                port: httpPort,
                targetPort: KustoContainerResource.DefaultHttpPort,
                name: KustoContainerResource.HttpEndpointName)
            .WithEnvironment("ACCEPT_EULA", "Y")
            .WithIconName("DatabaseMultiple")
            .ExcludeFromManifest()
            .WithKustoDefaults();

        AddKustoHealthChecksAndDatabaseManagement(resourceBuilder);
        AddKustoCustomCommands(resourceBuilder);

        return resourceBuilder;
    }

    /// <summary>
    /// Adds a Kusto read-write database to the application model.
    /// </summary>
    /// <param name="builder">The Kusto emulator resource builder.</param>
    /// <param name="name">The name of the resource. This name will be used as the connection string name when referenced in a dependency.</param>
    /// <param name="databaseName">The name of the database. If not provided, this defaults to the same value as <paramref name="name"/>.</param>
    /// <returns>A reference to the <see cref="IResourceBuilder{T}"/>.</returns>
    public static IResourceBuilder<KustoDatabaseResource> AddDatabase(
        this IResourceBuilder<KustoContainerResource> builder,
        [ResourceName] string name,
        string? databaseName = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Use the resource name as the database name if it's not provided.
        databaseName ??= name;

        var kustoDatabase = new KustoDatabaseResource(name, databaseName, builder.Resource);
        builder.Resource.Databases.Add(kustoDatabase);

        var resourceBuilder = builder.ApplicationBuilder
            .AddResource(kustoDatabase)
            .WithIconName("Database");

        // Register a health check that will be used to verify the database is available.
        KustoConnectionStringBuilder? kcsb = null;
        resourceBuilder.OnConnectionStringAvailable(async (db, _, ct) =>
        {
            var connectionString = await db.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false) ??
                throw new DistributedApplicationException($"ConnectionStringAvailableEvent published for resource '{db.Name}', but the connection string was null.");

            kcsb = CreateConnectionStringBuilder(connectionString);
        });

        var healthCheckKey = $"{kustoDatabase.Name}_check";
        resourceBuilder.ApplicationBuilder
            .Services
            .AddHealthChecks()
            .AddKustoHealthCheck(healthCheckKey, _ => kcsb, kustoDatabase);

        return resourceBuilder.WithHealthCheck(healthCheckKey);
    }

    /// <summary>
    /// Defines the script used to create the database.
    /// </summary>
    /// <remarks>
    /// This script is executed against the Kustainer emulator once the database exists. When it has completed, the database
    /// is marked with the function <c>AtcAspireCreationCompleted()</c> (folder <c>atc-aspire</c>), and the script doesn't
    /// run again for that database while it is kept: on a data volume (see
    /// <see cref="WithDataVolume(IResourceBuilder{KustoContainerResource}, string?)"/>) or in a container that is reused.
    /// A script that failed or was interrupted runs again on the next start. A script that has changed since it completed
    /// doesn't run against the kept database; a warning in the database's log says so.
    /// <para>
    /// A script can run more than once, e.g. again after it was interrupted, or when the emulator reports a temporary
    /// error, so write commands that can be repeated, such as <c>.create-merge</c>, <c>.create-or-alter</c> and
    /// <c>.set-or-replace</c>.
    /// </para>
    /// <para>
    /// The script runs as one control command. To run several commands, use
    /// <see cref="WithCreationScripts(IResourceBuilder{KustoDatabaseResource}, string[])"/>. A later call to either method
    /// replaces the script.
    /// </para>
    /// </remarks>
    /// <param name="builder">The resource builder to configure.</param>
    /// <param name="script">KQL script to create databases, tables, or data.</param>
    /// <returns>The resource builder.</returns>
    public static IResourceBuilder<KustoDatabaseResource> WithCreationScript(
        this IResourceBuilder<KustoDatabaseResource> builder,
        string script)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(script);

        builder.WithAnnotation(new KustoCreateDatabaseScriptAnnotation(script));

        return builder;
    }

    /// <summary>
    /// Defines several control commands to run, in order, when the database has been created, e.g. to create its tables
    /// and functions and add seed data.
    /// </summary>
    /// <remarks>
    /// The commands run as one <c>.execute database script</c> that stops at the first command that fails; the database
    /// then fails to start and its health check stays unhealthy. Like <see cref="WithCreationScript"/>, the script runs once
    /// per database, and a later call to either method replaces it.
    /// <para>
    /// When the script runs again, the commands before the one that failed have already run once, so write commands that
    /// can be repeated, such as <c>.create-merge</c>, <c>.create-or-alter</c> and <c>.set-or-replace</c>.
    /// </para>
    /// </remarks>
    /// <param name="builder">The resource builder to configure.</param>
    /// <param name="scripts">The control commands, e.g. <c>.create-merge table T (a: string)</c>.</param>
    /// <returns>The resource builder.</returns>
    public static IResourceBuilder<KustoDatabaseResource> WithCreationScripts(
        this IResourceBuilder<KustoDatabaseResource> builder,
        params string[] scripts)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(scripts);

        if (scripts.Length == 0)
        {
            throw new ArgumentException("At least one script is required.", nameof(scripts));
        }

        if (scripts.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A script can't be null, empty or white space.", nameof(scripts));
        }

        var script = ".execute database script with (ThrowOnErrors = true) <|\n" + string.Join("\n\n", scripts);

        return builder.WithCreationScript(script);
    }

    /// <summary>
    /// Adds a named volume for the data folder to a Kusto container resource, so its databases and their data are kept
    /// between AppHost runs.
    /// </summary>
    /// <remarks>
    /// The volume is mounted at <c>/kustodata</c>, where the databases are persisted. When the container is recreated, each
    /// database is attached from the volume, and its creation script only runs again if it didn't complete before; if the
    /// script has changed since, a warning says so. Remove the volume to start over.
    /// </remarks>
    /// <param name="builder">The resource builder.</param>
    /// <param name="name">The name of the volume. Defaults to an auto-generated name based on the application and resource names.</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/>.</returns>
    public static IResourceBuilder<KustoContainerResource> WithDataVolume(
        this IResourceBuilder<KustoContainerResource> builder,
        string? name = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithVolume(name ?? VolumeNameGenerator.Generate(builder, "data"), KustoEmulatorContainerDefaults.DefaultDataPath);
    }

    /// <summary>
    /// Creates the connection string builder for the clients the health checks and the database creation use, with the
    /// IPv4 loopback address instead of <c>localhost</c>.
    /// </summary>
    /// <remarks>
    /// Kusto.Data connects with one socket for all addresses of a host. On Linux a socket can't be reused after a failed
    /// connection attempt, so when <c>localhost</c> resolves to <c>::1</c> first and the emulator only answers on IPv4,
    /// every request fails and the emulator never turns healthy. The connection strings consumers get keep <c>localhost</c>.
    /// </remarks>
    /// <param name="connectionString">The emulator's or a database's connection string.</param>
    /// <returns>The connection string builder.</returns>
    internal static KustoConnectionStringBuilder CreateConnectionStringBuilder(
        string connectionString)
    {
        var builder = new KustoConnectionStringBuilder(connectionString);

        if (Uri.TryCreate(builder.DataSource, UriKind.Absolute, out var uri) &&
            string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            builder.DataSource = new UriBuilder(uri) { Host = IPAddress.Loopback.ToString() }
                .Uri
                .GetLeftPart(UriPartial.Path)
                .TrimEnd('/');
        }

        return builder;
    }

    /// <summary>
    /// Determines the image and tag based on the provided <see cref="KustoContainerImageType"/> type.
    /// </summary>
    /// <param name="imageType">The container image type.</param>
    /// <returns>Tuple containing the image and tag.</returns>
    private static (string Image, string Tag) GetImageAndTag(
        KustoContainerImageType imageType)
        => imageType switch
        {
            KustoContainerImageType.MarinerLinux => (KustoContainerImageTags.MarinerLinuxImage, KustoContainerImageTags.DefaultTag),
            _ => throw new ArgumentOutOfRangeException(nameof(imageType), imageType, "Unknown Kusto container image type."),
        };

    private static IResourceBuilder<KustoContainerResource> WithKustoDefaults(
        this IResourceBuilder<KustoContainerResource> builder) =>
        builder.WithOtlpExporter();

    /// <summary>
    /// Registers the emulator's health check and drives automatic database creation once the emulator is ready.
    /// </summary>
    private static void AddKustoHealthChecksAndDatabaseManagement(
        IResourceBuilder<KustoContainerResource> resourceBuilder)
    {
        var resource = resourceBuilder.Resource;

        KustoConnectionStringBuilder? kcsb = null;
        resourceBuilder.OnConnectionStringAvailable(async (res, _, ct) =>
        {
            var connectionString = await res.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false) ??
                throw new DistributedApplicationException($"ConnectionStringAvailableEvent published for resource '{res.Name}', but the connection string was null.");

            kcsb = CreateConnectionStringBuilder(connectionString);
        });

        var healthCheckKey = $"{resource.Name}_check";
        resourceBuilder.ApplicationBuilder
            .Services
            .AddHealthChecks()
            .AddKustoHealthCheck(healthCheckKey, _ => kcsb);

        // Create any databases now that the emulator is ready.
        resourceBuilder.OnResourceReady(async (res, evt, ct) =>
        {
            if (kcsb is null)
            {
                throw new DistributedApplicationException($"Connection string for Kusto resource '{res.Name}' is not set.");
            }

            using var adminProvider = KustoClientFactory.CreateCslAdminProvider(kcsb);

            foreach (var kustoDatabase in res.Databases)
            {
                await CreateDatabaseAsync(adminProvider, kustoDatabase, evt.Services, ct).ConfigureAwait(false);
            }
        });

        resourceBuilder.WithHealthCheck(healthCheckKey);
    }

    private static async Task CreateDatabaseAsync(
        ICslAdminProvider adminProvider,
        KustoDatabaseResource databaseResource,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var crp = new ClientRequestProperties
        {
            ClientRequestId = Guid.NewGuid().ToString(),
        };
        crp.SetParameter(ClientRequestProperties.OptionQueryConsistency, ClientRequestProperties.OptionQueryConsistency_Strong);

        var logger = serviceProvider.GetRequiredService<ResourceLoggerService>().GetLogger(databaseResource);
        var rns = serviceProvider.GetRequiredService<ResourceNotificationService>();

        var databaseName = databaseResource.DatabaseName;
        var customScript = databaseResource.GetCreationScript();

        LogCreatingDatabase(logger, databaseName);

        // The database's health check reports it unhealthy until the database and its creation script are done.
        databaseResource.CreationStatus = KustoDatabaseCreationStatus.Creating;

        try
        {
            // 1. A database that already exists is kept as it is: NetDefaultDB, or any database in a container that is
            //    reused (a persistent lifetime, or a restart from the dashboard).
            var isKept = await DatabaseExistsAsync(adminProvider, databaseName, crp, cancellationToken).ConfigureAwait(false);

            if (isKept)
            {
                LogDatabaseExists(logger, databaseName);
            }

            // 2. Otherwise, with a data volume, a database from an earlier run is attached from it, with its data.
            if (!isKept &&
                HasDataVolume(databaseResource.Parent) &&
                await TryAttachDatabaseAsync(adminProvider, databaseName, crp, logger, cancellationToken).ConfigureAwait(false))
            {
                LogAttachedDatabase(logger, databaseName);
                isKept = true;
            }

            // 3. Otherwise the database is created.
            if (!isKept)
            {
                var createDatabaseCommand = KustoEmulatorContainerDefaults.DefaultCreateDatabaseCommand(databaseName);
                await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
                    async _ => await adminProvider.ExecuteControlCommandAsync(databaseName, createDatabaseCommand, crp).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false);

                LogDatabaseCreated(logger, databaseName);
            }

            // 4. Run the custom creation script (tables, functions, seed data), unless it has already completed for a kept
            //    database, and mark the database when it has. A script that failed or was interrupted runs again.
            if (customScript is not null)
            {
                await RunCreationScriptAsync(adminProvider, databaseName, customScript, isKept, crp, logger, cancellationToken).ConfigureAwait(false);
            }

            databaseResource.CreationStatus = KustoDatabaseCreationStatus.Ready;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // Not a failure: the AppHost is stopping. The Kusto client can't be cancelled, so whatever it throws once the
            // token is cancelled ends up here; the database stays reported as being created.
            LogStoppedCreatingDatabase(logger, databaseName);
        }
        catch (Exception e)
        {
            databaseResource.CreationStatus = KustoDatabaseCreationStatus.Failed(e.Message);
            LogFailedToCreateDatabase(logger, e, databaseName);
            await rns.PublishUpdateAsync(databaseResource, state => state with
            {
                State = KnownResourceStates.FailedToStart,
            }).ConfigureAwait(false);
        }
    }

    private static async Task<bool> DatabaseExistsAsync(
        ICslAdminProvider adminProvider,
        string databaseName,
        ClientRequestProperties crp,
        CancellationToken cancellationToken)
    {
        using var reader = await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
            async _ => await adminProvider.ExecuteControlCommandAsync(KustoContainerResource.DefaultDbName, ".show databases", crp).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        return ContainsRow(reader, "DatabaseName", databaseName);
    }

    private static async Task RunCreationScriptAsync(
        ICslAdminProvider adminProvider,
        string databaseName,
        string customScript,
        bool isKept,
        ClientRequestProperties crp,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var scriptHash = KustoEmulatorContainerDefaults.GetScriptHash(customScript);
        var completedScriptHash = isKept
            ? await GetCompletedScriptHashAsync(adminProvider, databaseName, crp, cancellationToken).ConfigureAwait(false)
            : null;

        if (completedScriptHash is not null)
        {
            // A changed script isn't run against a database that has data: it could fail on commands that already ran,
            // e.g. .create table.
            if (completedScriptHash.Contains(scriptHash, StringComparison.Ordinal))
            {
                LogSkippedCreationScript(logger, databaseName);
            }
            else
            {
                LogSkippedChangedCreationScript(logger, databaseName);
            }

            return;
        }

        LogExecutingCreationScript(logger, databaseName);

        await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
            async _ => await adminProvider.ExecuteControlCommandAsync(databaseName, customScript, crp).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
            async _ => await adminProvider.ExecuteControlCommandAsync(databaseName, KustoEmulatorContainerDefaults.CreateCreationMarkerCommand(scriptHash), crp).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        LogCompletedCreationScript(logger, databaseName);
    }

    /// <summary>
    /// Gets the body of the database's creation marker function, which holds the hash of the creation script that
    /// completed.
    /// </summary>
    /// <returns>The function's body; or <see langword="null"/> when the database has no creation marker.</returns>
    private static async Task<string?> GetCompletedScriptHashAsync(
        ICslAdminProvider adminProvider,
        string databaseName,
        ClientRequestProperties crp,
        CancellationToken cancellationToken)
    {
        using var reader = await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
            async _ => await adminProvider.ExecuteControlCommandAsync(databaseName, ".show functions", crp).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        var nameOrdinal = reader.GetOrdinal("Name");
        var bodyOrdinal = reader.GetOrdinal("Body");

        while (reader.Read())
        {
            if (string.Equals(reader.GetString(nameOrdinal), KustoEmulatorContainerDefaults.CreationMarkerFunctionName, StringComparison.Ordinal))
            {
                return reader.GetString(bodyOrdinal);
            }
        }

        return null;
    }

    private static bool ContainsRow(
        IDataReader reader,
        string columnName,
        string value)
    {
        var ordinal = reader.GetOrdinal(columnName);

        while (reader.Read())
        {
            if (string.Equals(reader.GetString(ordinal), value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasDataVolume(KustoContainerResource resource)
        => resource.Annotations
            .OfType<ContainerMountAnnotation>()
            .Any(x => string.Equals(x.Target.TrimEnd('/'), KustoEmulatorContainerDefaults.DefaultDataPath, StringComparison.Ordinal));

    /// <summary>
    /// Attaches the database from the data volume, if an earlier run persisted it there.
    /// </summary>
    /// <returns><see langword="true"/> when the database was attached; <see langword="false"/> when the volume has no such database.</returns>
    /// <exception cref="DistributedApplicationException">
    /// The volume has the database, but the emulator can't attach it, e.g. because it was only partly written.
    /// </exception>
    private static async Task<bool> TryAttachDatabaseAsync(
        ICslAdminProvider adminProvider,
        string databaseName,
        ClientRequestProperties crp,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var attachDatabaseCommand = KustoEmulatorContainerDefaults.DefaultAttachDatabaseCommand(databaseName);

        try
        {
            await KustoEmulatorResiliencePipelines.Default.ExecuteAsync(
                async _ => await adminProvider.ExecuteControlCommandAsync(KustoContainerResource.DefaultDbName, attachDatabaseCommand, crp).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (KustoException ex) when (ex.FailureCode == (int)HttpStatusCode.NotFound)
        {
            // "Persistent storage path '.../md' does not exist": the volume has no such database yet.
            LogNoDatabaseToAttach(logger, databaseName, ex.Message);
            return false;
        }
        catch (KustoException ex)
        {
            throw new DistributedApplicationException(
                $"Attaching database '{databaseName}' from the data volume failed: {ex.Message} Remove the volume to start over.",
                ex);
        }
    }

    private static void AddKustoCustomCommands(
        IResourceBuilder<KustoContainerResource> resourceBuilder)
    {
        resourceBuilder.WithCommand(
            name: "open-kusto-explorer-desktop",
            displayName: "Open in Kusto Explorer (Desktop)",
            executeCommand: context => OnOpenInKustoExplorerDesktop(resourceBuilder, context),
            commandOptions: new CommandOptions
            {
                UpdateState = UpdateStateDesktop,
                IconName = "DatabaseSearch",
            });

        static ResourceCommandState UpdateStateDesktop(
            UpdateCommandStateContext context)
        {
            // The Desktop Kusto.Explorer is only available on Windows, so don't show the command on other platforms.
            if (!OperatingSystem.IsWindows())
            {
                return ResourceCommandState.Hidden;
            }

            return context.ResourceSnapshot.State?.Text == KnownResourceStates.Running
                ? ResourceCommandState.Enabled
                : ResourceCommandState.Disabled;
        }

        static async Task<ExecuteCommandResult> OnOpenInKustoExplorerDesktop(
            IResourceBuilder<KustoContainerResource> resourceBuilder,
            ExecuteCommandContext context)
        {
            var connectionString = await resourceBuilder
                .Resource
                .ConnectionStringExpression
                .GetValueAsync(context.CancellationToken)
                .ConfigureAwait(false) ??
                throw new DistributedApplicationException($"Connection string for Kusto resource '{resourceBuilder.Resource.Name}' is not set.");

            var launcher = new KustoClientToolLauncher();
            var result = launcher.TryLaunchKustoExplorer(title: string.Empty, resourceBuilder.Resource.Name, connectionString, requestText: string.Empty);

            return result ? CommandResults.Success() : CommandResults.Failure("Failed to launch Kusto Explorer");
        }
    }
}