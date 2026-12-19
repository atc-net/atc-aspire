// ReSharper disable AssignNullToNotNullAttribute
namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

public sealed class KustainerPublicApiTests
{
    [Fact]
    public void AddKustainerShouldThrowWhenBuilderIsNull()
    {
        // Arrange
        IDistributedApplicationBuilder builder = null!;
        const string name = "Kusto";

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => builder.AddKustainer(name));
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void AddKustainerShouldThrowWhenNameIsNull()
    {
        // Arrange
        IDistributedApplicationBuilder builder = new DistributedApplicationBuilder([]);
        string name = null!;

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => builder.AddKustainer(name));
        Assert.Equal(nameof(name), exception.ParamName);
    }

    [Fact]
    public void WithDataVolumeShouldThrowWhenBuilderIsNull()
    {
        // Arrange
        IResourceBuilder<KustoContainerResource> builder = null!;

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => builder.WithDataVolume());
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void AddDatabaseShouldThrowWhenBuilderIsNull()
    {
        // Arrange
        IResourceBuilder<KustoContainerResource> builder = null!;

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => builder.AddDatabase("mydb"));
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void WithCreationScriptShouldThrowWhenBuilderIsNull()
    {
        // Arrange
        IResourceBuilder<KustoDatabaseResource> builder = null!;

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => builder.WithCreationScript(".show tables"));
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WithCreationScriptShouldThrowWhenTheScriptIsEmpty(
        string? script)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder().AddKustainer().AddDatabase("mydb");

        // Act
        var exception = Record.Exception(() => builder.WithCreationScript(script!));

        // Assert
        Assert.Equal(nameof(script), Assert.IsAssignableFrom<ArgumentException>(exception).ParamName);
    }

    [Fact]
    public void WithCreationScriptsShouldThrowWhenBuilderIsNull()
    {
        // Arrange
        IResourceBuilder<KustoDatabaseResource> builder = null!;

        // Act
        var exception = Record.Exception(() => builder.WithCreationScripts(".show tables"));

        // Assert
        Assert.Equal(nameof(builder), Assert.IsType<ArgumentNullException>(exception).ParamName);
    }

    [Fact]
    public void WithCreationScriptsShouldThrowWhenNoScriptIsGiven()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder().AddKustainer().AddDatabase("mydb");

        // Act
        var exception = Record.Exception(() => builder.WithCreationScripts());

        // Assert
        Assert.Equal("scripts", Assert.IsType<ArgumentException>(exception).ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WithCreationScriptsShouldThrowWhenAScriptIsEmpty(
        string? emptyScript)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder().AddKustainer().AddDatabase("mydb");

        // Act
        var exception = Record.Exception(() => builder.WithCreationScripts(".create-merge table T (a: string)", emptyScript!));

        // Assert
        Assert.Equal("scripts", Assert.IsType<ArgumentException>(exception).ParamName);
    }

    [Fact]
    public void CtorKustoContainerResourceShouldThrowWhenNameIsNull()
    {
        // Arrange
        const string name = null!;

        // Act & Assert
        var exception = Assert.Throws<ArgumentNullException>(() => new KustoContainerResource(name!));
        Assert.Equal(nameof(name), exception.ParamName);
    }
}