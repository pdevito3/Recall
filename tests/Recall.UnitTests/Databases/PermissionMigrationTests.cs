namespace Recall.UnitTests.Databases;

using System.Text.RegularExpressions;
using Recall.Server.Domain.Users;
using Shouldly;

/// <summary>
/// A role gives its permissions in code (ADR 0027), so a new permission needs no grant. It needs a migration whose
/// <c>Down</c> calls <c>DeletePermission</c> with its name, so that after a rollback no override names a permission that
/// the old code does not know. <c>GrantPermissionToRole</c> reads <c>users.role</c>, which
/// <c>ReplaceTheRoleWithRoleSets</c> dropped, so only a migration before it can call it. See <c>docs/backend.md</c>,
/// section "Add a permission".
/// </summary>
public partial class PermissionMigrationTests
{
    private const string Migrations = "Recall.Server/Databases/Migrations";
    private const string RoleSetsMigration = "20261126093207_ReplaceTheRoleWithRoleSets";

    [Test]
    public void each_new_permission_has_a_migration_that_deletes_it_in_down()
    {
        // Arrange
        var known = PermissionsKnownToRoleSetsMigration();
        var deletedInDown = MigrationsSince(RoleSetsMigration)
            .SelectMany(file => DeletePermissions().Matches(DownBody(File.ReadAllText(file))))
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = Permission.ListNames().Except(known).Except(deletedInDown).ToList();

        // Assert
        missing.ShouldBeEmpty(
            """
            Add an EF Core migration whose Down calls migrationBuilder.DeletePermission("name"), so that after a rollback no override names a permission that the old code does not know. A role gives its permissions in code, so Up needs no grant.
            """);
    }

    [Test]
    public void only_a_migration_before_the_role_sets_calls_grant_permission_to_role()
    {
        // Act
        var callers = MigrationsSince(RoleSetsMigration)
            .Where(file => File.ReadAllText(file).Contains("GrantPermissionToRole(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        // Assert
        callers.ShouldBeEmpty(
            """
            GrantPermissionToRole reads users.role, which ReplaceTheRoleWithRoleSets dropped. Give the permission to a role in UserRole.cs, or call GrantPermissionToHoldersOf.
            """);
    }

    [Test]
    public void the_scan_reads_the_known_names_and_the_down_body()
    {
        // Act & Assert
        PermissionsKnownToRoleSetsMigration().ShouldContain(Permission.Names.ManageModelProviders);
        var migration = """
            protected override void Up(MigrationBuilder migrationBuilder) { migrationBuilder.DeletePermission("in_up"); }
            protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DeletePermission("manage_orders"); }
            """;
        DeletePermissions().Matches(DownBody(migration)).Select(match => match.Groups["name"].Value)
            .ShouldBe(["manage_orders"]);
    }

    /// <summary>The names that existed when the role sets landed. Admin gets each of them through the role in code.</summary>
    private static HashSet<string> PermissionsKnownToRoleSetsMigration()
    {
        var text = File.ReadAllText(Path.Combine(MigrationsFolder(), $"{RoleSetsMigration}.cs"));
        var values = AllPermissionsConstant().Match(text);
        values.Success.ShouldBeTrue($"{RoleSetsMigration}.cs has no AllPermissions constant.");
        return QuotedNames().Matches(values.Groups["values"].Value)
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> MigrationsSince(string migration)
        => Directory.EnumerateFiles(MigrationsFolder(), "2*.cs")
            .Where(file => !file.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .Where(file => string.CompareOrdinal(Path.GetFileNameWithoutExtension(file), migration) >= 0)
            .Order(StringComparer.Ordinal);

    private static string DownBody(string migration)
    {
        var start = migration.IndexOf("void Down(", StringComparison.Ordinal);
        return start < 0 ? "" : migration[start..];
    }

    [GeneratedRegex("""DeletePermission\(\s*"(?<name>[^"]+)"\s*\)""")]
    private static partial Regex DeletePermissions();

    [GeneratedRegex("""AllPermissions\s*=\s*"{3}(?<values>.*?)"{3}""", RegexOptions.Singleline)]
    private static partial Regex AllPermissionsConstant();

    [GeneratedRegex("""'(?<name>[a-z_]+)'""")]
    private static partial Regex QuotedNames();

    private static string MigrationsFolder() => Path.Combine(FindRepositoryRoot(), Migrations);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }
}
