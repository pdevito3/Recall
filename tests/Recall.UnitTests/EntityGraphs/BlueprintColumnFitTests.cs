namespace Recall.UnitTests.EntityGraphs;

using Recall.Server.Databases;
using Recall.Server.Domain;
using Recall.Server.Exceptions;
using Recall.SharedTestHelpers.EntityGraphs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;

/// <summary>
/// A fake text that is too long for its column fails only when LeanFake picks a long value, so a test fails at random. The
/// rule builds each blueprint many times and checks each text that a write sends, also in a complex property, against
/// the max length of its column in the EF model.
/// </summary>
public class BlueprintColumnFitTests
{
    private const int Builds = 200;

    [Test]
    public void each_fake_text_fits_its_column()
    {
        // Arrange
        using var context = new AppDbContextFactory().CreateDbContext([]);
        var tooLong = new SortedSet<string>(StringComparer.Ordinal);

        // Act
        for (var build = 0; build < Builds; build++)
        {
            foreach (var (blueprint, buildIt) in Blueprints())
            {
                BaseEntity[] entities;
                try
                {
                    entities = buildIt();
                }
                catch (ValidationException exception)
                {
                    tooLong.Add($"{blueprint}: {exception.Message}");
                    continue;
                }

                foreach (var entity in entities)
                {
                    var entityType = context.Model.FindEntityType(entity.GetType())!;
                    var entry = context.Entry(entity);
                    var texts = entityType.GetProperties().Select(p => (p, entry.Property(p).CurrentValue))
                        .Concat(entityType.GetComplexProperties().SelectMany(c => ComplexTexts(entry.ComplexProperty(c))));
                    foreach (var (property, value) in texts)
                    {
                        if (property.GetMaxLength() is not { } maxLength
                            || ProviderValue(property, value) is not string text)
                            continue;
                        var length = text.EnumerateRunes().Count();
                        if (length > maxLength)
                            tooLong.Add($"{entityType.GetTableName()}.{property.GetColumnName()}: max {maxLength}, a fake of {length}");
                    }
                }
            }
        }

        // Assert
        tooLong.ShouldBeEmpty(
            "Make the Derive of the blueprint in SharedTestHelpers/EntityGraphs/Blueprints.cs, or the rule in " +
            "SharedTestHelpers/Fakes/*Rules.cs, give a value that fits the column, for example g.Lorem.Letter(n) or a " +
            "cut with [..Math.Min(text.Length, Entity.NameMaxLength)].");
    }

    [Test]
    public void the_rule_builds_each_blueprint()
    {
        // Act & Assert
        Blueprints().Select(b => b.Blueprint).Order(StringComparer.Ordinal).ShouldBe(
            typeof(Blueprints).GetFields().Select(f => f.Name).Order(StringComparer.Ordinal),
            "Add the new blueprint to Blueprints() of BlueprintColumnFitTests.");
    }

    private static IEnumerable<(IProperty Property, object? Value)> ComplexTexts(ComplexPropertyEntry entry)
        => entry.CurrentValue is null
            ? []
            : entry.Metadata.ComplexType.GetProperties().Select(p => (p, entry.Property(p).CurrentValue))
                .Concat(entry.Metadata.ComplexType.GetComplexProperties().SelectMany(c => ComplexTexts(entry.ComplexProperty(c))));

    private static object? ProviderValue(IProperty property, object? value)
        => value is not null && property.GetTypeMapping().Converter is { } converter ? converter.ConvertToProvider(value) : value;

    private static IEnumerable<(string Blueprint, Func<BaseEntity[]> Build)> Blueprints()
    {
        yield return ("Tenant", () => { TestGraph.Start(out _).AddTenant(out var tenant); return [tenant]; });
        yield return ("User", () => { TestGraph.Start(out _).AddTenant(out _).AddUser(out var user); return [user]; });
        yield return ("Agent", () => { TestGraph.Start(out _).AddTenant(out _).AddAgent(out var agent); return [agent]; });
        yield return ("Session", () => { TestGraph.Start(out var seed).Under(seed.User).AddSession(out var session); return [session]; });
        yield return ("Person", () => { TestGraph.Start(out var seed).Under(seed.User).AddPerson(out var person); return [person]; });
        yield return ("Correction", () => { TestGraph.Start(out var seed).Under(seed.User).AddCorrection(out var correction); return [correction]; });
        yield return ("LifeDetail", () => { TestGraph.Start(out var seed).Under(seed.User).AddLifeDetail(out var detail); return [detail]; });
    }
}
