namespace Recall.UnitTests.Architecture;

using System.Reflection;
using Mono.Cecil;
using Recall.ArchitectureFixtures;
using Recall.Server.Auth;
using Recall.Server.Auth.Entities;
using Shouldly;

/// <summary>
/// <see cref="SessionStore"/> is the only writer of <c>auth_sessions</c>. A session and a personal access token are rows
/// of one table, so a write in another place can end or keep a sign-in past the rules of the store, such as the end
/// reason and the log of each end. See <c>docs/adr/0023-personal-access-tokens-are-auth-sessions.md</c>.
/// </summary>
public class AuthSessionWriterTests
{
    private static readonly string[] WriteMethods =
        ["Add", "AddAsync", "AddRange", "AddRangeAsync", "Remove", "RemoveRange", "Update", "UpdateRange", "Attach", "AttachRange"];

    [Test]
    public void only_the_session_store_writes_an_auth_session()
    {
        // Act & Assert
        WritersOutsideTheStore(typeof(SessionStore).Assembly).ShouldBeEmpty(
            "Revoke or end a session through SessionStore. Add a method to SessionStore for a new kind of write, such as " +
            "SessionStore.RemoveSessionsOfUserInSaveAsync for a write in the save of the caller.");
    }

    [Test]
    public void rule_finds_a_write_through_the_set_the_context_the_entry_and_execute_update()
    {
        // Act & Assert
        WritersOutsideTheStore(typeof(FixtureMarker).Assembly).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.AddsThroughTheContext: DbContext.Add",
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.DeletesThroughTheEntryState: DbContext.Entry",
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.EndsWithExecuteUpdate: EntityFrameworkQueryableExtensions.ExecuteUpdateAsync",
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.RemovesARangeOfObjects: DbContext.RemoveRange",
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.RemovesThroughTheSet: DbSet`1.Remove",
            "Recall.ArchitectureFixtures.Core.AuthSessionWriters.RevokesThroughTheEntry: DbContext.Entry",
        ]);
    }

    private static string[] WritersOutsideTheStore(Assembly assembly)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        return module.GetTypes()
            .Where(type => Outermost(type).FullName != typeof(SessionStore).FullName)
            .SelectMany(type => type.Methods.Where(m => m.HasBody).SelectMany(method => method.Body.Instructions
                .Select(i => i.Operand as MethodReference)
                .OfType<MethodReference>()
                .Where(call => WritesAnAuthSession(call) || WritesAnObjectIn(method, call))
                .Select(call => $"{Outermost(type).FullName}: {call.DeclaringType.Name}.{call.Name}")))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool WritesAnAuthSession(MethodReference method)
    {
        if (method.DeclaringType is GenericInstanceType { ElementType.FullName: "Microsoft.EntityFrameworkCore.DbSet`1" } set
            && IsAuthSession(set.GenericArguments[0]))
            return WriteMethods.Contains(method.Name);
        if (method is not GenericInstanceMethod generic || !generic.GenericArguments.Any(IsAuthSession))
            return false;
        return method.DeclaringType.FullName == "Microsoft.EntityFrameworkCore.DbContext" && WriteMethods.Append("Entry").Contains(method.Name)
               || method.Name.StartsWith("ExecuteUpdate", StringComparison.Ordinal)
               || method.Name.StartsWith("ExecuteDelete", StringComparison.Ordinal);
    }

    private static bool WritesAnObjectIn(MethodDefinition method, MethodReference call)
        => call is not GenericInstanceMethod
           && call.DeclaringType.FullName == "Microsoft.EntityFrameworkCore.DbContext"
           && WriteMethods.Append("Entry").Contains(call.Name)
           && MentionsAnAuthSession(method);

    private static bool MentionsAnAuthSession(MethodDefinition method)
        => method.Parameters.Any(p => Mentions(p.ParameterType))
           || method.Body.Variables.Any(v => Mentions(v.VariableType))
           || method.Body.Instructions.Any(i => i.Operand switch
           {
               MethodReference called => Mentions(called.DeclaringType) || Mentions(called.ReturnType)
                                         || called is GenericInstanceMethod g && g.GenericArguments.Any(Mentions),
               FieldReference field => Mentions(field.FieldType),
               TypeReference type => Mentions(type),
               _ => false,
           });

    private static bool Mentions(TypeReference type)
        => type.FullName.Contains(typeof(AuthSession).FullName!, StringComparison.Ordinal);

    private static bool IsAuthSession(TypeReference type) => type.FullName == typeof(AuthSession).FullName;

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
