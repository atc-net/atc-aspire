namespace Atc.Aspire.Hosting.Tests;

public sealed class ReferenceAndWaitForBuilderExtensionsTests
{
    private const string ConnectionString = "Server=localhost;Database=db";

    [Fact]
    public async Task WithReferenceAndWaitFor_Defaults_InjectsTheConnectionStringUnderTheSourceName()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["ConnectionStrings:db"] = ConnectionString;
        var db = builder.AddConnectionString("db");

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithReferenceAndWaitFor(db);

        // Assert
        var environment = await TestHelpers.GetEnvironmentVariables(consumer.Resource);
        environment.Should().Contain("ConnectionStrings__db", ConnectionString);
    }

    [Fact]
    public async Task WithReferenceAndWaitFor_ConnectionName_InjectsTheConnectionStringUnderThatName()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration["ConnectionStrings:db"] = ConnectionString;
        var db = builder.AddConnectionString("db");

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithReferenceAndWaitFor(db, "orders");

        // Assert
        var environment = await TestHelpers.GetEnvironmentVariables(consumer.Resource);
        environment.Should().Contain("ConnectionStrings__orders", ConnectionString);
        environment.Should().NotContainKey("ConnectionStrings__db");
    }

    [Fact]
    public void WithReferenceAndWaitFor_Source_WaitsForTheSource()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var db = builder.AddConnectionString("db");

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithReferenceAndWaitFor(db);

        // Assert
        consumer.Resource.Annotations.OfType<WaitAnnotation>()
            .Should().ContainSingle()
            .Which.Resource.Should().BeSameAs(db.Resource);
    }
}