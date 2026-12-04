namespace Recall.UnitTests.Architecture;

using System.Collections;
using System.Reflection;
using Recall.ArchitectureFixtures;
using Recall.Server.Resources;
using Shouldly;

/// <summary>
/// An <see cref="IRunsAgainWhenRaced"/> request has no <c>Version</c>. With a version, a lost race is a stale version
/// on each run, so the behavior runs the command <c>MaxRuns</c> times, and the caller gets a concurrent change, not the
/// stale version that tells it to load the record again. The rule reads the request and each DTO in it, at any depth.
/// A DTO is a class or a struct of the assembly of the request, or a list of these types. A <c>uint</c> named
/// <c>[Name]Version</c>, such as the version of a parent, is a version too.
/// </summary>
public class RunAgainRequestTests
{
    /// <summary>The versions that a marked command may send, each with the reason.</summary>
    private static readonly string[] AllowedVersions =
    [
        // Not the row version: a stale one throws StaleMetadataVersionException, which the run again does not catch
        "Recall.Server.Domain.Sessions.Features.SetSessionMetadata+Command.Dto.MetadataVersion",
    ];

    [Test]
    public void no_request_that_runs_again_when_raced_has_a_version()
    {
        // Act & Assert
        VersionsInRunAgainRequests(typeof(PagedList).Assembly).Except(AllowedVersions).ShouldBeEmpty(
            "A command that sends a version gets a stale version when it loses a race. Remove IRunsAgainWhenRaced from " +
            "it, or remove the version. See docs/backend/concurrency.md.");
    }

    [Test]
    public void rule_finds_a_version_on_the_request_in_a_dto_in_a_list_of_dtos_on_a_struct_and_of_a_parent()
    {
        // Act & Assert
        VersionsInRunAgainRequests(typeof(FixtureMarker).Assembly).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.RunAgainCommandWithParentVersion.TenantVersion",
            "Recall.ArchitectureFixtures.Core.RunAgainCommandWithVersion.Version",
            "Recall.ArchitectureFixtures.Core.RunAgainCommandWithVersionInDto.Body.Version",
            "Recall.ArchitectureFixtures.Core.RunAgainCommandWithVersionInDtoList.Lines.Version",
            "Recall.ArchitectureFixtures.Core.RunAgainStructCommandWithVersion.Version",
            "Recall.ArchitectureFixtures.Core.RunAgainStructCommandWithVersionInDto.Body.Version",
        ]);
    }

    private static string[] VersionsInRunAgainRequests(Assembly assembly)
        => assembly.GetTypes()
            .Where(type => (type.IsValueType || type is { IsClass: true, IsAbstract: false }) && typeof(IRunsAgainWhenRaced).IsAssignableFrom(type))
            .SelectMany(type => VersionPaths(type, type.FullName!, assembly, []))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> VersionPaths(Type type, string path, Assembly owner, HashSet<Type> visited)
    {
        if (!visited.Add(type))
            yield break;

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var propertyPath = $"{path}.{property.Name}";
            if (string.Equals(property.Name, "Version", StringComparison.OrdinalIgnoreCase)
                || property.PropertyType == typeof(uint) && property.Name.EndsWith("Version", StringComparison.Ordinal))
            {
                yield return propertyPath;
                continue;
            }

            var dto = ElementOf(property.PropertyType) ?? property.PropertyType;
            if ((dto.IsClass || dto.IsValueType) && dto != typeof(string) && dto.Assembly == owner)
                foreach (var nested in VersionPaths(dto, propertyPath, owner, visited))
                    yield return nested;
        }
    }

    private static Type? ElementOf(Type type)
        => type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type)
            ? null
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GetGenericArguments()[0];
}
