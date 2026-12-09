namespace Recall.FunctionalTests.FunctionalTests.OpenApi;

using System.Reflection;
using System.Runtime.CompilerServices;
using MediatR;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.Server.Databases;
using Recall.Server.Exceptions;
using Recall.Server.Resources;

/// <summary>
/// Finds what the endpoint methods of the Server can reach: a throw of <see cref="ForbiddenAccessException"/>, or a
/// command that <see cref="RaceRetryBehavior{TRequest,TResponse}"/> runs again. It follows each call inside the Server
/// from the endpoint method, through the MediatR request that the method makes, to the handler of the request. A call
/// through an interface or into another assembly ends the walk.
/// </summary>
internal sealed class EndpointReach
{
    // The save maps the trigger of a deleted journal owner to 403 for each write. That is not a check of the caller.
    private static readonly HashSet<string> NotACheckOfTheCaller = [typeof(DatabaseConflict).FullName!];

    private static readonly string ForbiddenType = typeof(ForbiddenAccessException).FullName!;

    private static readonly HashSet<string> StateMachineAttributes =
    [
        typeof(AsyncStateMachineAttribute).FullName!,
        typeof(AsyncIteratorStateMachineAttribute).FullName!,
        typeof(IteratorStateMachineAttribute).FullName!,
    ];

    private static readonly string RacedType = typeof(IRunsAgainWhenRaced).FullName!;

    private readonly ModuleDefinition _module;
    private readonly ILookup<string, MethodDefinition> _handlersByRequest;
    private readonly HashSet<string> _racedCommands;

    private EndpointReach(ModuleDefinition module)
    {
        _module = module;
        _racedCommands = module.GetTypes()
            .Where(type => type.Interfaces.Any(i => i.InterfaceType.FullName == RacedType))
            .Select(type => type.FullName)
            .ToHashSet(StringComparer.Ordinal);
        _handlersByRequest = module.GetTypes()
            .SelectMany(type => type.Interfaces
                .Select(i => i.InterfaceType)
                .OfType<GenericInstanceType>()
                .Where(i => i.ElementType.FullName.StartsWith(typeof(IRequestHandler<>).Namespace + ".IRequestHandler`", StringComparison.Ordinal))
                .SelectMany(i => type.Methods
                    .Where(m => m.Name == nameof(IRequestHandler<IRequest>.Handle))
                    .Select(m => (Request: i.GenericArguments[0].GetElementType().FullName, Handle: m))))
            .ToLookup(h => h.Request, h => h.Handle, StringComparer.Ordinal);
    }

    public static EndpointReach Of(Assembly server)
        => new(ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(server.Location))));

    public bool CanThrowForbidden(MethodInfo endpointMethod)
        => Reaches(endpointMethod, method => Creates(method, type => type == ForbiddenType));

    public bool SendsRacedCommand(MethodInfo endpointMethod)
        => Reaches(endpointMethod, method => Creates(method, _racedCommands.Contains));

    private bool Reaches(MethodInfo endpointMethod, Func<MethodDefinition, bool> found)
    {
        var start = (MethodDefinition)_module.LookupToken(endpointMethod.MetadataToken);
        var seen = new HashSet<MethodDefinition>();
        var queue = new Queue<MethodDefinition>([start]);
        while (queue.TryDequeue(out var method))
        {
            if (!seen.Add(method) || !method.HasBody || NotACheckOfTheCaller.Contains(Outermost(method.DeclaringType).FullName))
                continue;
            if (found(method))
                return true;
            foreach (var callee in Callees(method))
                queue.Enqueue(callee);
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
                foreach (var handle in _handlersByRequest[reference.DeclaringType.GetElementType().FullName])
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
