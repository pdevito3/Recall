namespace Recall.UnitTests.Databases;

using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Recall.Server.Databases;
using Recall.Server.Domain;
using Recall.Server.Domain.Tenants;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

/// <summary>
/// Each entity has one place for its EF configuration: a sealed <c>IEntityTypeConfiguration&lt;T&gt;</c> in
/// <c>Databases/EntityConfigurations</c>, which <c>ApplyConfigurationsFromAssembly</c> finds. A configuration in
/// <c>OnModelCreating</c> is a second place, and the next change to the entity misses it. See
/// <c>docs/backend/entity-configurations.md</c>.
/// </summary>
public partial class EntityConfigurationShapeTests
{
    private static readonly Assembly Server = typeof(AppDbContext).Assembly;

    [Test]
    public void entity_configurations_are_sealed()
    {
        // Act
        var broken = Server.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsSealed: false }
                && type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
            .Select(type => type.FullName!)
            .ToList();

        // Assert
        broken.ShouldBeEmpty("Make the entity configuration a sealed class.");
    }

    [Test]
    public void on_model_creating_configures_no_entity()
    {
        // Act
        var calls = EntityCallsOfOnModelCreating(typeof(AppDbContext));

        // Assert
        calls.ShouldBeEmpty(
            "Move the configuration of the entity to its IEntityTypeConfiguration<T> in Databases/EntityConfigurations. " +
            "OnModelCreating only applies the configurations of the assembly.");
    }

    [Test]
    public void each_table_and_column_name_is_snake_case()
    {
        // Arrange
        var model = DesignTimeModel();

        // Act
        var broken = model.GetEntityTypes()
            .SelectMany(entity => entity.GetTableName() is { } table
                ? entity.GetProperties()
                    .Select(p => p.GetColumnName(StoreObjectIdentifier.Table(table, entity.GetSchema())))
                    .OfType<string>()
                    .Prepend(table)
                    .Select(name => $"{entity.DisplayName()}: {name}")
                : [])
            .Where(entry => !SnakeCase().IsMatch(entry[(entry.IndexOf(": ", StringComparison.Ordinal) + 2)..]))
            .Distinct()
            .ToList();

        // Assert
        broken.ShouldBeEmpty(
            "Name each table and column in snake_case: lower-case letters, digits, and underscores. The context sets the " +
            "names, so do not set ToTable or HasColumnName to another form.");
    }

    [Test]
    public void each_tenant_column_has_a_client_no_action_key_to_tenant_and_an_index()
    {
        // Arrange
        var model = DesignTimeModel();

        // Act
        var broken = model.GetEntityTypes()
            .Where(IsTenantOwnedEntity)
            .SelectMany(entity => TenantColumnProblems(entity).Select(problem => $"{entity.DisplayName()}: {problem}"))
            .ToList();

        // Assert
        broken.ShouldBeEmpty(
            "Relate TenantId to Tenant with HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId)" +
            ".OnDelete(DeleteBehavior.ClientNoAction), and add HasIndex(e => e.TenantId). See docs/multi-tenancy.md.");
    }

    private static bool IsTenantOwnedEntity(IEntityType entity)
        => !entity.IsOwned() && entity.ClrType.IsAssignableTo(typeof(ITenantable)) && entity.ClrType.IsAssignableTo(typeof(BaseEntity));

    private static IEnumerable<string> TenantColumnProblems(IEntityType entity)
    {
        var tenantId = entity.FindProperty(nameof(ITenantable.TenantId));
        if (tenantId is null)
        {
            yield return "no TenantId column";
            yield break;
        }
        var key = entity.GetForeignKeys().FirstOrDefault(fk => fk.Properties is [var p] && p == tenantId
            && fk.PrincipalEntityType.ClrType == typeof(Tenant));
        if (key is null)
            yield return "no foreign key from TenantId to Tenant";
        else if (key.DeleteBehavior != DeleteBehavior.ClientNoAction)
            yield return $"the foreign key to Tenant is {key.DeleteBehavior}, not ClientNoAction";
        if (!entity.GetIndexes().Any(index => index.Properties.Count > 0 && index.Properties[0] == tenantId))
            yield return "no index that starts with TenantId";
    }

    private static IModel DesignTimeModel()
    {
        using var context = new AppDbContextFactory().CreateDbContext([]);
        return context.GetService<IDesignTimeModel>().Model;
    }

    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex SnakeCase();

    private static string[] EntityCallsOfOnModelCreating(Type context)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(context.Assembly.Location)));
        var onModelCreating = module.GetType(context.FullName).Methods.Single(m => m.Name == "OnModelCreating");
        return onModelCreating.Body.Instructions
            .Where(i => i is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference { Name: "Entity" or "Owned" or "ComplexType" } method }
                && method.DeclaringType.FullName == typeof(ModelBuilder).FullName)
            .Select(i => ((MethodReference)i.Operand).FullName)
            .ToArray();
    }
}
