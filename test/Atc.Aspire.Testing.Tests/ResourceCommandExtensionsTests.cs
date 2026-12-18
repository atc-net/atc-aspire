namespace Atc.Aspire.Testing.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public sealed class ResourceCommandExtensionsTests(ITestOutputHelper output)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task StartAndWaitForExitAsync_ReturnsTheExitCodeOfEveryRun()
    {
        // Arrange: the first run succeeds and the second fails, so each run has its own exit code
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var failNextRun = false;
        builder.AddExecutable("version", "dotnet", ".")
            .WithArgs(context => context.Args.Add(failNextRun ? "--this-option-does-not-exist" : "--version"))
            .WithExplicitStart();

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        // Act
        var firstExitCode = await app.StartAndWaitForExitAsync("version", Timeout, cancellationToken);
        failNextRun = true;
        var secondExitCode = await app.StartAndWaitForExitAsync("version", Timeout, cancellationToken);

        // Assert
        firstExitCode.Should().Be(0);
        secondExitCode.Should().NotBe(0);
    }

    [Fact]
    public async Task StartAndWaitForExitAsync_ReturnsANonZeroExitCodeForAFailingRun()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        builder.AddExecutable("failing", "dotnet", ".", "--this-option-does-not-exist").WithExplicitStart();

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        // Act
        var exitCode = await app.StartAndWaitForExitAsync("failing", Timeout, cancellationToken);

        // Assert
        exitCode.Should().NotBe(0);
    }

    [Fact]
    public async Task StartAndWaitForExitAsync_ThrowsWhenTheResourceFailsToStart()
    {
        // Arrange: the executable doesn't exist, so the resource fails to start instead of running
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        builder.AddExecutable("missing", "this-executable-does-not-exist", ".").WithExplicitStart();

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        // Act
        var exception = await Record.ExceptionAsync(async () =>
        {
            await app.StartAndWaitForExitAsync("missing", Timeout, cancellationToken);
        });

        // Assert
        exception.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Be("The resource 'missing' failed to start.");
    }
}