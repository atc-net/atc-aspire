namespace Atc.Aspire.Testing;

/// <summary>
/// Extension methods for waiting, in a test, until the resources of a started <see cref="DistributedApplication"/> have
/// logged a text.
/// </summary>
/// <remarks>
/// Based on the log helpers in Aspire's own tests (Aspire.Hosting.Tests).
/// </remarks>
public static class LoggerNotificationExtensions
{
    /// <summary>
    /// Waits for the specified text to be logged.
    /// </summary>
    /// <param name="app">The <see cref="DistributedApplication" /> instance to watch.</param>
    /// <param name="logText">The text to wait for.</param>
    /// <param name="resourceName">An optional resource name to filter the logs for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when a resource has logged the text.</returns>
    public static Task WaitForTextAsync(
        this DistributedApplication app,
        string logText,
        string? resourceName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentException.ThrowIfNullOrEmpty(logText);

        return WaitForTextAsync(app, (log) => log.Contains(logText, StringComparison.OrdinalIgnoreCase), resourceName, cancellationToken);
    }

    /// <summary>
    /// Waits for the specified text to be logged.
    /// </summary>
    /// <param name="app">The <see cref="DistributedApplication" /> instance to watch.</param>
    /// <param name="logTexts">Any text to wait for.</param>
    /// <param name="resourceName">An optional resource name to filter the logs for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when a resource has logged any of the texts.</returns>
    public static Task WaitForTextAsync(
        this DistributedApplication app,
        IEnumerable<string> logTexts,
        string? resourceName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(logTexts);

        return app.WaitForTextAsync((log) => logTexts.Any(x => log.Contains(x, StringComparison.OrdinalIgnoreCase)), resourceName, cancellationToken);
    }

    /// <summary>
    /// Waits for the specified text to be logged.
    /// </summary>
    /// <param name="app">The <see cref="DistributedApplication" /> instance to watch.</param>
    /// <param name="predicate">A predicate checking the text to wait for.</param>
    /// <param name="resourceName">An optional resource name to filter the logs for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// A task that completes when a resource has logged a line the predicate accepts, and is canceled when the
    /// cancellation token is canceled or the application stops first. It fails with the exception the predicate
    /// throws.
    /// </returns>
    public static async Task WaitForTextAsync(
        this DistributedApplication app,
        Predicate<string> predicate,
        string? resourceName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(predicate);

        var hostApplicationLifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();

        using var watchCts = CancellationTokenSource.CreateLinkedTokenSource(hostApplicationLifetime.ApplicationStopping, cancellationToken);

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Returns once the watch is cancelled: by a match, the cancellation token or the application stopping.
        await WatchNotificationsAsync(app, resourceName, predicate, tcs, watchCts).ConfigureAwait(false);

        await tcs.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for all the specified texts to be logged.
    /// </summary>
    /// <param name="app">The <see cref="DistributedApplication" /> instance to watch.</param>
    /// <param name="logTexts">Any text to wait for.</param>
    /// <param name="resourceName">An optional resource name to filter the logs for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every text has been logged.</returns>
    public static async Task WaitForAllTextAsync(
        this DistributedApplication app,
        IEnumerable<string> logTexts,
        string? resourceName = null,
        CancellationToken cancellationToken = default)
    {
        var table = logTexts.ToList();

        // Each resource's logs are watched on their own, so the predicate can run for several resources at once.
        var tableLock = new Lock();

        try
        {
            await app.WaitForTextAsync(
                    (log) =>
                    {
                        lock (tableLock)
                        {
                            foreach (var text in table)
                            {
                                if (log.Contains(text, StringComparison.OrdinalIgnoreCase))
                                {
                                    table.Remove(text);
                                    break;
                                }
                            }

                            return table.Count == 0;
                        }
                    },
                    resourceName,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TaskCanceledException te) when (cancellationToken.IsCancellationRequested)
        {
            string missing;

            lock (tableLock)
            {
                missing = string.Join("', '", table);
            }

            throw new TaskCanceledException($"Task was canceled before these messages were found: '{missing}'", te);
        }
    }

    private static async Task WatchNotificationsAsync(
        DistributedApplication app,
        string? resourceName,
        Predicate<string> predicate,
        TaskCompletionSource tcs,
        CancellationTokenSource cancellationTokenSource)
    {
        var resourceNotificationService = app.Services.GetRequiredService<ResourceNotificationService>();
        var resourceLoggerService = app.Services.GetRequiredService<ResourceLoggerService>();

        var loggingResourceIds = new HashSet<string>(StringComparer.Ordinal);
        var logWatchTasks = new List<Task>();

        try
        {
            await foreach (var resourceEvent in resourceNotificationService.WatchAsync(cancellationTokenSource.Token).ConfigureAwait(false))
            {
                if (resourceName != null && !string.Equals(resourceEvent.Resource.Name, resourceName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var resourceId = resourceEvent.ResourceId;

                if (loggingResourceIds.Add(resourceId))
                {
                    // Start watching the logs for this resource ID
                    logWatchTasks.Add(WatchResourceLogsAsync(tcs, resourceId, predicate, resourceLoggerService, cancellationTokenSource));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected if the application stops prematurely or the text was detected.
            tcs.TrySetCanceled(cancellationTokenSource.Token);
        }
        catch (Exception ex)
        {
            tcs.TrySetException(ex);
            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
        }

        // The log watches end with the cancellation; wait for them, so the caller can dispose the token source.
        try
        {
            await Task.WhenAll(logWatchTasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected: the watches are cancelled.
        }
    }

    private static async Task WatchResourceLogsAsync(
        TaskCompletionSource tcs,
        string resourceId,
        Predicate<string> predicate,
        ResourceLoggerService resourceLoggerService,
        CancellationTokenSource cancellationTokenSource)
    {
        try
        {
            await foreach (var logEvent in resourceLoggerService.WatchAsync(resourceId).WithCancellation(cancellationTokenSource.Token).ConfigureAwait(false))
            {
                foreach (var line in logEvent)
                {
                    if (predicate(line.Content))
                    {
                        // Two resources may log a matching line at the same time; the first one wins.
                        if (tcs.TrySetResult())
                        {
                            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
                        }

                        return;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationTokenSource.IsCancellationRequested)
        {
            // The predicate or the log watch failed: end the wait with the exception, instead of waiting until it's
            // cancelled. When the wait already has its result, e.g. another resource logged a matching line at the same
            // time, the exception is ignored.
            if (tcs.TrySetException(ex))
            {
                await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
            }
        }
    }
}