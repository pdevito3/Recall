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

/// <summary>
/// Finds what the endpoint methods of the Server can reach: a throw of <see cref="ForbiddenAccessException"/>, or a
/// command that <see cref="RaceRetryBehavior{TRequest,TResponse}"/> runs again. It follows each call inside the Server
/// from the endpoint method, through the MediatR request that the method makes, to the handler of the request, and from
/// a new domain event to each of its handlers, which run in the save. Any other call through an interface or into
/// another assembly ends the walk, so a save through <c>DbContext.SaveChangesAsync</c> does not reach
/// <see cref="JournalWriteRule"/>. The walk counts that 403 when the endpoint uses a journal type and calls a save.
/// </summary>
internal sealed class EndpointReach
{
    // The save maps the trigger of a deleted journal owner to 403 for each write. That is not a check of the caller.
    private static readonly HashSet<string> NotACheckOfTheCaller = [typeof(DatabaseConflict).FullName!];

    // The save runs this rule for each write. It refuses only a change to a journal row, so the walk counts it only for
    // an endpoint that uses a journal type.
    private static readonly string JournalRule = typeof(JournalWriteRule).FullName!;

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
    }

    /// <param name="server">The assembly of the Server.</param>
    /// <param name="model">The model of AppDbContext, which names the journal types.</param>
    public static EndpointReach Of(Assembly server, IModel model)
        => new(ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(server.Location))),
            model.GetEntityTypes().Where(JournalWriteRule.IsJournal).Select(type => type.ClrType));

    public bool CanThrowForbidden(MethodInfo endpointMethod)
        => Reaches(endpointMethod, method => Creates(method, type => type == ForbiddenType))
            || (Reaches(endpointMethod, UsesJournalType) && Reaches(endpointMethod, Saves));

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
            if (!seen.Add(method) || !method.HasBody || NotACheckOfTheCaller.Contains(outermost) || outermost == JournalRule)
                continue;
            if (found(method))
                return true;
            foreach (var callee in Callees(method))
                queue.Enqueue(callee);
        }

        return false;
    }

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
                yield return callee;
            if (instruction.OpCode.Code == Code.Newobj)
            {
                foreach (var handle in _handlersByMessage[reference.DeclaringType.GetElementType().FullName])
                    yield return handle;
            }
        }
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
