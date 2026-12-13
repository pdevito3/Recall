namespace Recall.UnitTests.Databases;

using System.Reflection;
using Recall.Server.Databases;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Migrations.Design;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

public class ModelSnapshotTests
{
    // `dotnet ef migrations has-pending-model-changes` compares only the DDL, so it misses a change with no DDL, such as a navigation.
    [Test]
    public void the_committed_model_snapshot_is_the_snapshot_that_the_next_migration_writes()
    {
        // Arrange
        using var context = new AppDbContextFactory().CreateDbContext([]);
        var services = new ServiceCollection()
            .AddEntityFrameworkDesignTimeServices()
            .AddDbContextDesignTimeServices(context);
        ProviderDesignTimeServices().ConfigureDesignTimeServices(services);
        using var provider = services.BuildServiceProvider();
        var scaffolder = provider.GetRequiredService<IMigrationsScaffolder>();
        var committedPath = Path.Combine(FindRepositoryRoot(), "Recall.Server", "Databases", "Migrations", "AppDbContextModelSnapshot.cs");

        // Act
        var probe = scaffolder.ScaffoldMigration("Probe", "Recall.Server");
        var scaffolded = ModelLines(probe.SnapshotCode.Replace(
            probe.MigrationId, context.Database.GetMigrations().Last(), StringComparison.Ordinal));
        var committed = ModelLines(File.ReadAllText(committedPath));

        // Assert
        var line = committed.Zip(scaffolded).TakeWhile(pair => pair.First == pair.Second).Count();
        committed.SequenceEqual(scaffolded).ShouldBeTrue(
            $"The committed model snapshot is not current. Line {line + 1} is `{LineAt(committed, line)}`, " +
            $"but the next migration writes `{LineAt(scaffolded, line)}`. " +
            "Add a migration to update the snapshot. See docs/backend.md#migrations.");
    }

    // The EF Core version is not part of the model.
    private static string[] ModelLines(string snapshot)
        => snapshot.ReplaceLineEndings("\n")
            .Split('\n')
            .Select(line => line.Contains(".HasAnnotation(\"ProductVersion\",", StringComparison.Ordinal) ? string.Empty : line)
            .ToArray();

    private static string LineAt(string[] lines, int index)
        => index < lines.Length ? lines[index] : "(end of file)";

    // The same lookup as `dotnet ef`: the provider names its design-time services in an assembly attribute.
    private static IDesignTimeServices ProviderDesignTimeServices()
    {
        var provider = typeof(SqliteDbContextOptionsBuilderExtensions).Assembly;
        var typeName = provider.GetCustomAttribute<DesignTimeProviderServicesAttribute>()!.TypeName;
        return (IDesignTimeServices)Activator.CreateInstance(provider.GetType(typeName, throwOnError: true)!)!;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
