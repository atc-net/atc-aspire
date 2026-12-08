namespace Atc.Aspire.Hosting.Tests;

public sealed class ExternalServiceTargetBuilderExtensionsTests
{
    private const string ParameterName = "catalog-api-target-url";
    private const string LocalUrl = "https://localhost:5001";
    private const string DevUrl = "https://api.catalog.dev.example.com";

    [Fact]
    public void AddExternalServiceWithTargets_Targets_AddsAnExternalServiceWithTheUrlParameterAndAHealthCheck()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var catalog = AddCatalog(builder);

        // Assert
        catalog.Resource.Name.Should().Be("catalog");
        catalog.Resource.Uri.Should().BeNull();
        catalog.Resource.UrlParameter.Should().NotBeNull();
        catalog.Resource.UrlParameter!.Name.Should().Be(ParameterName);
        catalog.Resource.Annotations.OfType<HealthCheckAnnotation>().Should().ContainSingle();
    }

    [Fact]
    public void AddExternalServiceWithTargets_Targets_AddsAHiddenParameterWithADescription()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var parameter = AddCatalog(builder).Resource.UrlParameter!;

        // Assert
        builder.Resources.Should().Contain(parameter);
        parameter.Secret.Should().BeFalse();
        parameter.Description.Should().Be("The URL of Catalog API");

        var snapshot = parameter.Annotations.OfType<ResourceSnapshotAnnotation>().Single().InitialSnapshot;
        snapshot.IsHidden.Should().BeTrue();
        snapshot.ResourceType.Should().Be("CustomHiddenParameterType");
    }

    [Fact]
    public void AddExternalServiceWithTargets_Targets_AsksForTheUrlAsAChoiceBetweenTheTargetsInOrder()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var parameter = AddCatalog(builder).Resource.UrlParameter!;

        // Act
#pragma warning disable ASPIREINTERACTION001
        var input = parameter.Annotations.OfType<InputGeneratorAnnotation>().Single().InputGenerator(parameter);

        // Assert
        input.InputType.Should().Be(InputType.Choice);
#pragma warning restore ASPIREINTERACTION001
        input.Name.Should().Be(ParameterName);
        input.Label.Should().Be("Catalog API Target Environment");
        input.Options.Should().Equal(
            KeyValuePair.Create(LocalUrl, "LOCAL"),
            KeyValuePair.Create(DevUrl, "DEV"));
    }

    [Fact]
    public void AddExternalServiceWithTargets_NoTargets_Throws()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var act = () => builder.AddExternalServiceWithTargets("catalog", ParameterName, "Catalog API");

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("targets");
    }

    [Fact]
    public void AddExternalServiceWithTargets_TargetWithoutName_Throws()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var act = () => builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            "Catalog API",
            new ExternalServiceTarget(" ", LocalUrl));

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("targets");
    }

    [Fact]
    public void AddExternalServiceWithTargets_NullTarget_Throws()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var act = () => builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            "Catalog API",
            new ExternalServiceTarget("LOCAL", LocalUrl),
            null!);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("targets");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AddExternalServiceWithTargets_BlankDisplayName_Throws(
        string displayName)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var act = () => builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            displayName,
            new ExternalServiceTarget("LOCAL", LocalUrl));

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(displayName));
    }

    [Theory]
    [InlineData("/catalog")]
    [InlineData("catalog")]
    [InlineData("localhost:5001")]
    [InlineData("ftp://localhost:5001")]
    [InlineData("file:///catalog")]
    public void AddExternalServiceWithTargets_TargetWithoutAnHttpUrl_Throws(
        string address)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var act = () => builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            "Catalog API",
            new ExternalServiceTarget("LOCAL", address));

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("targets");
    }

    [Theory]
    [InlineData("http://localhost:5001")]
    [InlineData("https://localhost:5001")]
    public void AddExternalServiceWithTargets_TargetWithAnHttpUrl_AddsTheExternalService(
        string address)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();

        // Act
        var catalog = builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            "Catalog API",
            new ExternalServiceTarget("LOCAL", address));

        // Assert
        catalog.Resource.UrlParameter.Should().NotBeNull();
    }

    [Fact]
    public async Task WithExternalServiceReference_Defaults_SetsTheBaseAddressToTheChosenUrl()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        builder.Configuration[$"Parameters:{ParameterName}"] = DevUrl;
        var catalog = AddCatalog(builder);

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithExternalServiceReference(catalog, "CatalogServiceClient");

        // Assert
        var environment = await TestHelpers.GetEnvironmentVariables(consumer.Resource);
        environment.Should().Contain("CatalogServiceClient__BaseAddress", DevUrl);
    }

    [Fact]
    public async Task WithExternalServiceReference_StaticUrl_SetsTheBaseAddressToTheUrl()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var catalog = builder.AddExternalService("catalog", DevUrl);

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithExternalServiceReference(catalog, "CatalogServiceClient");

        // Assert
        var environment = await TestHelpers.GetEnvironmentVariables(consumer.Resource);
        environment.Should().Contain("CatalogServiceClient__BaseAddress", new Uri(DevUrl).ToString());
    }

    [Fact]
    public void WithExternalServiceReference_Defaults_ReferencesTheExternalServiceWithoutWaitingForIt()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var catalog = AddCatalog(builder);

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithExternalServiceReference(catalog, "CatalogServiceClient");

        // Assert
        consumer.Resource.Annotations.OfType<ResourceRelationshipAnnotation>()
            .Should().Contain(x => x.Resource == catalog.Resource && x.Type == "Reference");
        consumer.Resource.Annotations.OfType<WaitAnnotation>().Should().BeEmpty();
    }

    [Fact]
    public void WithExternalServiceReference_Defaults_ShowsTheExternalServiceAsAChild()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var catalog = AddCatalog(builder);

        // Act
        var consumer = builder
            .AddContainer("consumer", "consumer-image")
            .WithExternalServiceReference(catalog, "CatalogServiceClient");

        // Assert
        catalog.Resource.Annotations.OfType<ResourceRelationshipAnnotation>()
            .Should().ContainSingle(x => x.Type == "Parent")
            .Which.Resource.Should().BeSameAs(consumer.Resource);
    }

    [Fact]
    public void WithExternalServiceReference_NotShownAsChild_AddsNoParent()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var catalog = AddCatalog(builder);

        // Act
        builder
            .AddContainer("consumer", "consumer-image")
            .WithExternalServiceReference(catalog, "CatalogServiceClient", showAsChild: false);

        // Assert
        catalog.Resource.Annotations.OfType<ResourceRelationshipAnnotation>()
            .Should().NotContain(x => x.Type == "Parent");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void WithExternalServiceReference_BlankSectionName_Throws(
        string serviceClientSectionName)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder();
        var catalog = AddCatalog(builder);
        var consumer = builder.AddContainer("consumer", "consumer-image");

        // Act
        var act = () => consumer.WithExternalServiceReference(catalog, serviceClientSectionName);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(serviceClientSectionName));
    }

    private static IResourceBuilder<ExternalServiceResource> AddCatalog(
        IDistributedApplicationBuilder builder)
        => builder.AddExternalServiceWithTargets(
            "catalog",
            ParameterName,
            "Catalog API",
            new("LOCAL", LocalUrl),
            new("DEV", DevUrl));
}