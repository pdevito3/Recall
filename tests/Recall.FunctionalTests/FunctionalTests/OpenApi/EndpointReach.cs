namespace Recall.FunctionalTests.FunctionalTests.OpenApi;

using System.Reflection;
using System.Runtime.CompilerServices;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.Server.Databases;
using Recall.Server.Domain;
using Recall.Server.Exceptions;
using Recall.Server.Resources;

internal sealed class EndpointReach
{
    private static readonly HashSet<string> NotACheckOfTheCaller = [typeof(DatabaseConflict).FullName!];

    private static readonly string SaveRuleForJournalRows = typeof(JournalWriteRule).FullName!;

    private static readonly string DbContextType = typeof(DbContext).FullName!;

    private static readonly string ForbiddenType = typeof(ForbiddenAccessException).FullName!;

    private static readonly HashSet<string> StateMachineAttributes =
    [
        typeof(AsyncStateMachineAttribute).FullName!,
        typeof(AsyncIteratorStateMachineAttribute).FullName!,
        typeof(IteratorStateMachineAttribute).FullName!,
    ];

    private static readonly string RacedType = typeof(IRunsAgainWhenRaced).FullName!;

    private static readonly string RequestHandlerPrefix = typeof(IRequestHandler<>).Namespace + ".IRequestHandler`";

    private static readonly string EventHandlerType = typeof(IDomainEventHandler<>).FullName!;

    private readonly ModuleDefinition _module;
    private readonly ILookup<string, MethodDefinition> _handlersByMessage;
    private readonly ILookup<string, MethodDefinition> _implementations;
    private readonly HashSet<string> _racedCommands;
    private readonly HashSet<string> _journalTypes;

    private EndpointReach(ModuleDefinition module, IEnumerable<Type> journalTypes)
    {
        _module = module;
        _journalTypes = journalTypes.Select(type => type.FullName!).ToHashSet(StringComparer.Ordinal);
        _racedCommands = module.GetTypes()
            .Where(type => type.Interfaces.Any(i => i.InterfaceType.FullName == RacedType))
            .Select(type => type.FullName)
            .ToHashSet(StringComparer.Ordinal);
        _handlersByMessage = module.GetTypes()
            .SelectMany(type => type.Interfaces
                .Select(i => i.InterfaceType)
                .OfType<GenericInstanceType>()
                .Where(i => i.ElementType.FullName.StartsWith(RequestHandlerPrefix, StringComparison.Ordinal)
                    || i.ElementType.FullName == EventHandlerType)
                .SelectMany(i => type.Methods
                    .Where(m => m.Name == nameof(IRequestHandler<IRequest>.Handle))
                    .Select(m => (Message: i.GenericArguments[0].GetElementType().FullName, Handle: m))))
            .ToLookup(h => h.Message, h => h.Handle, StringComparer.Ordinal);
        _implementations = module.GetTypes()
            .Where(type => !type.IsInterface)
            .SelectMany(type => Supertypes(module, type)
                .SelectMany(super => type.Methods
                    .Where(m => m.HasBody)
                    .Select(m => (Key: ImplementationKey(super, m.Name), Method: m))))
            .ToLookup(i => i.Key, i => i.Method, StringComparer.Ordinal);
    }

    public static EndpointReach Of(Assembly server, IModel model)
        => new(ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(server.Location))),
            model.GetEntityTypes().Where(JournalWriteRule.IsJournal).Select(type => type.ClrType));

    public bool CanThrowForbidden(MethodInfo endpointMethod)
        => Reaches(endpointMethod, method => Creates(method, type => type == ForbiddenType))
            || WritesAJournalRowInTheSave(endpointMethod);

    public bool SendsRacedCommand(MethodInfo endpointMethod)
        => Reaches(endpointMethod, method => Creates(method, _racedCommands.Contains));

    private bool Reaches(MethodInfo endpointMethod, Func<MethodDefinition, bool> found)
    {
        var start = (MethodDefinition)_module.LookupToken(endpointMethod.MetadataToken);
        var seen = new HashSet<MethodDefinition>();
        var queue = new Queue<MethodDefinition>([start]);
        while (queue.TryDequeue(out var method))
        {
            var outermost = Outermost(method.DeclaringType).FullName;
            if (!seen.Add(method) || !method.HasBody || NotACheckOfTheCaller.Contains(outermost) || outermost == SaveRuleForJournalRows)
                continue;
            if (found(method))
                return true;
            foreach (var callee in Callees(method))
                queue.Enqueue(callee);
        }

        return false;
    }

    private bool WritesAJournalRowInTheSave(MethodInfo endpointMethod)
        => Reaches(endpointMethod, UsesJournalType) && Reaches(endpointMethod, Saves);

    private bool UsesJournalType(MethodDefinition method)
        => method.Body.Instructions.Any(i => i.Operand is MemberReference member
            && (_journalTypes.Contains(member.DeclaringType?.GetElementType().FullName ?? "")
                || (member is TypeReference type && _journalTypes.Contains(type.GetElementType().FullName))
                || (member is MethodReference { ReturnType: GenericInstanceType returned }
                    && returned.GenericArguments.Any(a => _journalTypes.Contains(a.GetElementType().FullName)))));

    private static bool Saves(MethodDefinition method)
        => method.Body.Instructions.Any(i => i.Operand is MethodReference { Name: var name } call
            && name.StartsWith("SaveChanges", StringComparison.Ordinal)
            && IsDbContext(call.DeclaringType.Resolve()));

    private static bool IsDbContext(TypeDefinition? type)
    {
        while (type is not null)
        {
            if (type.FullName == DbContextType)
                return true;
            type = type.BaseType?.Resolve();
        }

        return false;
    }

    private static bool Creates(MethodDefinition method, Func<string, bool> isType)
        => method.Body.Instructions.Any(i => i.OpCode.Code == Code.Newobj
            && i.Operand is MethodReference { DeclaringType: var type } && isType(type.GetElementType().FullName));

    private IEnumerable<MethodDefinition> Callees(MethodDefinition method)
    {
        foreach (var attribute in method.CustomAttributes.Where(a => StateMachineAttributes.Contains(a.AttributeType.FullName)))
        {
            if (attribute.ConstructorArguments[0].Value is TypeReference { } machine && machine.Resolve() is { } type)
            {
                foreach (var moveNext in type.Methods.Where(m => m.Name == "MoveNext"))
                    yield return moveNext;
            }
        }

        foreach (var instruction in method.Body.Instructions)
        {
            if (instruction.Operand is not MethodReference reference || reference.DeclaringType.GetElementType().Scope != _module)
                continue;
            if (reference.Resolve() is { } callee)
            {
                yield return callee;
                if (!callee.HasBody)
                {
                    foreach (var implementation in _implementations[ImplementationKey(callee.DeclaringType.FullName, callee.Name)])
                        yield return implementation;
                }
            }
            if (instruction.OpCode.Code == Code.Newobj)
            {
                foreach (var handle in _handlersByMessage[reference.DeclaringType.GetElementType().FullName])
                    yield return handle;
            }
        }
    }

    // A call through an interface or an abstract method goes to each method of the same name in a type that implements
    // or derives from it. An explicit implementation has the name of the interface in front of its own.
    private static string ImplementationKey(string supertype, string method) => $"{supertype}::{method[(method.LastIndexOf('.') + 1)..]}";

    private static IEnumerable<string> Supertypes(ModuleDefinition module, TypeDefinition type)
    {
        foreach (var implemented in type.Interfaces)
            yield return implemented.InterfaceType.GetElementType().FullName;
        for (var baseType = type.BaseType; baseType?.GetElementType().Scope == module; baseType = baseType.Resolve()?.BaseType)
            yield return baseType.GetElementType().FullName;
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
