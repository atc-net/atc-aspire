namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public class KustainerFunctionalTests
{
    private readonly ITestOutputHelper output;

    public KustainerFunctionalTests(ITestOutputHelper output)
        => this.output = output;

    [Fact]
    public async Task VerifyKustainerResource()
    {
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var kustainer = builder.AddKustainer();

        await using var app = await builder.BuildAsync(TestContext.Current.CancellationToken);
        await app.StartAsync(TestContext.Current.CancellationToken);

        await app.WaitForTextAsync("Connect to this node by using the connection string", kustainer.Resource.Name, TestContext.Current.CancellationToken);

        var connectionString = await kustainer.Resource.ConnectionStringExpression.GetValueAsync(TestContext.Current.CancellationToken);
        Assert.False(string.IsNullOrEmpty(connectionString));
    }
}