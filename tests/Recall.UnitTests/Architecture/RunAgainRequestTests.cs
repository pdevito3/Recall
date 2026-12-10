namespace Recall.UnitTests.Architecture;

using System.Collections;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.ArchitectureFixtures;
using Recall.Server.Domain;
using Recall.Server.Exceptions;
using Recall.Server.Resources;
using Shouldly;

/// <summary>
/// An <see cref="IRunsAgainWhenRaced"/> request has no <c>Version</c>. With a version, a lost race is a stale version
/// on each run, so the behavior runs the command <c>MaxRuns</c> times, and the caller gets a concurrent change, not the
/// stale version that tells it to load the record again. The rule reads the request and each DTO in it, at any depth.
/// A DTO is a class or a struct of the assembly of the request, or a list of these types.
/// </summary>
public class RunAgainRequestTests
{
    [Test]
    public void no_request_that_runs_again_when_raced_has_a_version()
    {
        // Act & Assert
        VersionsInRunAgainRequests(typeof(PagedList).Assembly).ShouldBeEmpty(
            "A command that sends a version gets a stale version when it loses a race. Remove IRunsAgainWhenRaced from " +
            "it, remove the version, or send it as a SeenVersion that the domain checks with StaleSeenVersionException. " +
            "See docs/backend/concurrency.md.");
    }

    [Test]
    public void a_method_that_reads_a_seen_version_throws_no_stale_version()
    {
        // Act & Assert
        MethodsThatCheckASeenVersionAsARowVersion(typeof(PagedList).Assembly).ShouldBeEmpty(
            "A stale SeenVersion throws an exception that RaceRetryBehavior does not catch, such as " +
            "StaleSeenVersionException. With a StaleVersionException, the command runs again on each stale run, and the " +
            "caller gets a concurrent change. See docs/backend/concurrency.md.");
    }

    [Test]
    public void rule_finds_a_seen_version_that_throws_a_stale_version()
    {
        // Act & Assert
        MethodsThatCheckASeenVersionAsARowVersion(typeof(FixtureMarker).Assembly).ShouldBe(
            ["Recall.ArchitectureFixtures.Core.SeenVersionCheckedAsARowVersion.Check"]);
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
            if (property.PropertyType == typeof(SeenVersion))
                continue;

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

    private static string[] MethodsThatCheckASeenVersionAsARowVersion(Assembly assembly)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        return module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody
                && method.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.FullName: var owner } && owner == typeof(SeenVersion).FullName)
                && method.Body.Instructions.Any(ThrowsAStaleVersion))
            .Select(method => $"{method.DeclaringType.FullName.Replace('/', '+')}.{method.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool ThrowsAStaleVersion(Instruction instruction)
        => instruction.Operand is MethodReference method
           && (instruction.OpCode == OpCodes.Newobj && method.DeclaringType.FullName == typeof(StaleVersionException).FullName
               || method.Name == "GuardVersion" && method.DeclaringType.FullName == typeof(BaseEntity).FullName);
}
