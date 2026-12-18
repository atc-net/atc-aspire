namespace Atc.Aspire.Testing.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public sealed class LoggerNotificationExtensionsTests(ITestOutputHelper output)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task WaitForTextAsync_FailsWithTheExceptionThePredicateThrows()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        builder.AddExecutable("version", "dotnet", ".", "--version");

        await using var app = await builder.BuildAsync(cancellationToken);

        // Act
        var waiting = app.WaitForTextAsync(
            _ => throw new InvalidOperationException("The predicate failed."),
            "version",
            cancellationToken);

        await app.StartAsync(cancellationToken);

        var failure = await Record.ExceptionAsync(() => waiting.WaitAsync(Timeout, cancellationToken));

        // Assert
        failure.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Be("The predicate failed.");
    }
}