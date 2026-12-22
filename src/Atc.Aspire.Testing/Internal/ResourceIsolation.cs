#pragma warning disable ASPIREPERSISTENCE001 // Experimental, but the only way to change the lifetime of any resource
namespace Atc.Aspire.Testing.Internal;

/// <summary>
/// Changes an AppHost's resources, so a test run shares no containers and volumes with another run of the AppHost,
/// e.g. the one a developer has running.
/// </summary>
internal static class ResourceIsolation
{
    /// <summary>
    /// Gives every resource a session lifetime and every container a unique name.
    /// </summary>
    /// <param name="resources">The AppHost's resources.</param>
    public static void IsolateContainers(IEnumerable<IResource> resources)
    {
        foreach (var resource in resources)
        {
            UseSessionLifetime(resource);

            // A fixed name is taken when the other run's container has it. Without it, Aspire makes a unique name.
            RemoveAnnotations<ContainerNameAnnotation>(resource);
        }
    }

    /// <summary>
    /// Replaces the named volumes with new ones.
    /// </summary>
    /// <param name="resources">The AppHost's resources.</param>
    /// <param name="volumeSuffix">The suffix, unique to the run, for the names of the new volumes.</param>
    /// <returns>
    /// The names of the volumes the run creates. The container runtime keeps named volumes, so the caller removes them.
    /// </returns>
    public static IReadOnlyList<string> IsolateVolumes(
        IEnumerable<IResource> resources,
        string volumeSuffix)
    {
        // By annotation and not by type: an Azure emulator is a container, but not a ContainerResource.
        var volumes = resources
            .Where(resource => resource.IsContainer())
            .SelectMany(resource => resource.Annotations
                .OfType<ContainerMountAnnotation>()
                .Where(mount => mount.Type == ContainerMountType.Volume && !string.IsNullOrEmpty(mount.Source))
                .Select(mount => (Resource: resource, Mount: mount)))
            .DistinctBy(x => x.Mount) // An Azure resource that runs as a container has the container's own annotations
            .GroupBy(x => x.Mount.Source, StringComparer.Ordinal)
            .ToList();

        var createdVolumes = new List<string>();

        foreach (var volume in volumes)
        {
            var mounts = volume.ToList();

            // Nothing in the AppHost writes to the volume, so it was filled elsewhere, and the run can't damage it.
            if (mounts.TrueForAll(x => x.Mount.IsReadOnly))
            {
                continue;
            }

            // When a container is restarted, Aspire deletes it and creates a new one. The new container finds the volume,
            // and the data in it, by the volume's name. With a volume without a name, it would start with an empty one.
            var isolatedName = $"{volume.Key}-{volumeSuffix}";
            createdVolumes.Add(isolatedName);

            foreach (var (resource, mount) in mounts)
            {
                var index = resource.Annotations.IndexOf(mount);
                resource.Annotations[index] = new ContainerMountAnnotation(isolatedName, mount.Target, mount.Type, mount.IsReadOnly);
            }
        }

        return createdVolumes;
    }

    /// <summary>
    /// Removes the lifetime, as a resource without one lives as long as the application.
    /// </summary>
    private static void UseSessionLifetime(IResource resource)
    {
        // WithLifetime adds both annotations, and Aspire only reads the second when there is no PersistenceAnnotation.
        RemoveAnnotations<PersistenceAnnotation>(resource);
        RemoveAnnotations<ContainerLifetimeAnnotation>(resource);
    }

    private static void RemoveAnnotations<TAnnotation>(IResource resource)
        where TAnnotation : IResourceAnnotation
    {
        foreach (var annotation in resource.Annotations.OfType<TAnnotation>().ToList())
        {
            resource.Annotations.Remove(annotation);
        }
    }
}