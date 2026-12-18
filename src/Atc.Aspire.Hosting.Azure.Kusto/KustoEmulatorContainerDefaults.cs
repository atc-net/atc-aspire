namespace Atc.Aspire.Hosting.Azure.Kusto;

/// <summary>
/// Default values for the Kustainer (Kusto emulator) container.
/// </summary>
internal static class KustoEmulatorContainerDefaults
{
    /// <summary>
    /// The folder in the container that <c>WithDataVolume</c> mounts. The databases are persisted under it, in
    /// <see cref="DefaultPersistencePath"/>.
    /// </summary>
    public const string DefaultDataPath = "/kustodata";

    /// <summary>
    /// The default (emulator local) path used for persisting Kusto databases. It is under <see cref="DefaultDataPath"/>,
    /// so a volume mounted there keeps the databases across container restarts.
    /// </summary>
    /// <remarks>/kustodata/dbs/</remarks>
    public const string DefaultPersistencePath = "/kustodata/dbs/";

    /// <summary>
    /// The name of the function that marks a database whose creation script has completed, so the script doesn't run
    /// again for a database that is kept, e.g. on a data volume or in a reused container.
    /// </summary>
    public const string CreationMarkerFunctionName = "AtcAspireCreationCompleted";

    /// <summary>
    /// The command that writes the creation marker function into the database.
    /// </summary>
    public const string CreateCreationMarkerCommand =
        ".create-or-alter function with (folder = \"atc-aspire\", docstring = \"Written by Atc.Aspire.Hosting.Azure.Kusto " +
        "when the database's creation script has completed. Drop it to run the script again on the next start.\") " +
        CreationMarkerFunctionName + "() { true }";

    /// <summary>
    /// Builds the default database creation command, persisting metadata and data under
    /// <paramref name="persistencePathRoot"/>.
    /// </summary>
    /// <param name="dbName">The name of the database to create.</param>
    /// <param name="persistencePathRoot">The root path used to persist the database.</param>
    /// <returns>A KQL command that creates the database if it does not already exist.</returns>
    public static string DefaultCreateDatabaseCommand(
        string dbName,
        string persistencePathRoot = DefaultPersistencePath)
    {
        var root = persistencePathRoot.AsSpan().TrimEnd('/');

        return CslCommandGenerator.GenerateDatabaseCreateCommand(
            dbName,
            metadataPersistentPath: $"{root}/{dbName}/md",
            dataPersistentPath: $"{root}/{dbName}/data",
            ifNotExists: true);
    }

    /// <summary>
    /// Builds the command that attaches a database persisted by <see cref="DefaultCreateDatabaseCommand"/>, e.g. from a
    /// volume after the container was recreated.
    /// </summary>
    /// <param name="dbName">The name of the database to attach.</param>
    /// <param name="persistencePathRoot">The root path the database was persisted under.</param>
    /// <returns>A KQL command that attaches the database, with its data, from its metadata folder.</returns>
    public static string DefaultAttachDatabaseCommand(
        string dbName,
        string persistencePathRoot = DefaultPersistencePath)
    {
        var root = persistencePathRoot.AsSpan().TrimEnd('/');

        return $".attach database {CslSyntaxGenerator.NormalizeName(dbName)} from h\"{root}/{dbName}/md\"";
    }
}