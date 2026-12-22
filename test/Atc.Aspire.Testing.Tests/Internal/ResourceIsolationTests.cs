#pragma warning disable ASPIREPERSISTENCE001 // Experimental, but an AppHost can use it
namespace Atc.Aspire.Testing.Tests.Internal;

public sealed class ResourceIsolationTests
{
    private const string Suffix = "1a2b3c4d";

    private readonly IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder();

    [Fact]
    public void IsolateContainers_RemovesThePersistentLifetimeOfAContainer()
    {
        // Arrange
        var container = AddContainer("db").WithLifetime(ContainerLifetime.Persistent);

        // Act
        ResourceIsolation.IsolateContainers(builder.Resources);

        // Assert
        ShouldHaveNoLifetime(container.Resource);
    }

    [Fact]
    public void IsolateContainers_RemovesTheLifetimeOfEveryKindOfResource()
    {
        // Arrange
        var container = AddContainer("db").WithPersistentLifetime();
        var executable = builder.AddExecutable("tool", "dotnet", ".").WithPersistentLifetime();
        var follower = builder.AddExecutable("follower", "dotnet", ".").WithLifetimeOf(container);
        var child = AddContainer("child").WithParentProcessLifetime(Environment.ProcessId);

        // Act
        ResourceIsolation.IsolateContainers(builder.Resources);

        // Assert
        ShouldHaveNoLifetime(container.Resource);
        ShouldHaveNoLifetime(executable.Resource);
        ShouldHaveNoLifetime(follower.Resource);
        ShouldHaveNoLifetime(child.Resource);
    }

    [Fact]
    public void IsolateContainers_RemovesTheContainerName()
    {
        // Arrange
        var container = AddContainer("db").WithContainerName("my-db");

        // Act
        ResourceIsolation.IsolateContainers(builder.Resources);

        // Assert
        container.Resource.Annotations.OfType<ContainerNameAnnotation>().Should().BeEmpty();
    }

    [Fact]
    public void IsolateContainers_KeepsTheVolumes()
    {
        // Arrange
        var container = AddContainer("db").WithVolume("db-data", "/data").WithLifetime(ContainerLifetime.Persistent);
        var mount = GetMounts(container).Single();

        // Act
        ResourceIsolation.IsolateContainers(builder.Resources);

        // Assert
        ShouldHaveNoLifetime(container.Resource);
        GetMounts(container).Should().Equal(mount);
    }

    [Fact]
    public void IsolateVolumes_ReplacesANamedVolumeWithANewOne()
    {
        // Arrange
        var container = AddContainer("db").WithVolume("db-data", "/data");

        // Act
        var createdVolumes = IsolateVolumes();

        // Assert
        createdVolumes.Should().Equal("db-data-1a2b3c4d");
        GetMounts(container).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ContainerMountAnnotation("db-data-1a2b3c4d", "/data", ContainerMountType.Volume, isReadOnly: false));
    }

    [Fact]
    public void IsolateVolumes_GivesContainersThatShareAVolumeTheSameNewVolume()
    {
        // Arrange
        var writer = AddContainer("writer").WithVolume("shared", "/out");
        var reader = AddContainer("reader").WithVolume("shared", "/in", isReadOnly: true);

        // Act
        var createdVolumes = IsolateVolumes();

        // Assert
        createdVolumes.Should().Equal("shared-1a2b3c4d");
        GetMounts(writer).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ContainerMountAnnotation("shared-1a2b3c4d", "/out", ContainerMountType.Volume, isReadOnly: false));
        GetMounts(reader).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new ContainerMountAnnotation("shared-1a2b3c4d", "/in", ContainerMountType.Volume, isReadOnly: true));
    }

    [Fact]
    public void IsolateVolumes_KeepsAVolumeThatIsOnlyMountedReadOnly()
    {
        // Arrange
        var container = AddContainer("db").WithVolume("seed", "/seed", isReadOnly: true);
        var mount = GetMounts(container).Single();

        // Act
        var createdVolumes = IsolateVolumes();

        // Assert
        createdVolumes.Should().BeEmpty();
        GetMounts(container).Should().Equal(mount);
    }

    [Fact]
    public void IsolateVolumes_KeepsBindMountsAndAnonymousVolumes()
    {
        // Arrange
        var container = AddContainer("db")
            .WithBindMount("config", "/config")
            .WithVolume("/cache");
        var mounts = GetMounts(container);

        // Act
        var createdVolumes = IsolateVolumes();

        // Assert
        createdVolumes.Should().BeEmpty();
        GetMounts(container).Should().Equal(mounts);
    }

    [Fact]
    public void Isolation_IncludesAContainerThatIsNotAContainerResource()
    {
        // Arrange: an Azure emulator is the Azure resource with a container image
        var emulator = builder
            .AddResource(new EmulatorResource("emulator"))
            .WithAnnotation(new ContainerImageAnnotation { Image = "emulator" })
            .WithAnnotation(new ContainerMountAnnotation("emulator-data", "/data", ContainerMountType.Volume, isReadOnly: false))
            .WithAnnotation(new ContainerLifetimeAnnotation { Lifetime = ContainerLifetime.Persistent });

        // Act
        ResourceIsolation.IsolateContainers(builder.Resources);
        IsolateVolumes();

        // Assert
        ShouldHaveNoLifetime(emulator.Resource);
        GetMounts(emulator).Should().ContainSingle().Which.Source.Should().Be("emulator-data-1a2b3c4d");
    }

    private IResourceBuilder<ContainerResource> AddContainer(string name)
        => builder.AddContainer(name, "image");

    private IReadOnlyList<string> IsolateVolumes()
        => ResourceIsolation.IsolateVolumes(builder.Resources, Suffix);

    private static List<ContainerMountAnnotation> GetMounts<T>(
        IResourceBuilder<T> resource)
        where T : IResource
        => resource.Resource.Annotations.OfType<ContainerMountAnnotation>().ToList();

    private static void ShouldHaveNoLifetime(IResource resource)
    {
        resource.Annotations.OfType<PersistenceAnnotation>().Should().BeEmpty();
        resource.Annotations.OfType<ContainerLifetimeAnnotation>().Should().BeEmpty();
    }

    private sealed class EmulatorResource(string name) : Resource(name);
}