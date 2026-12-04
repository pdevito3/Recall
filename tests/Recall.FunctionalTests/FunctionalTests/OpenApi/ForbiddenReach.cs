namespace Recall.FunctionalTests.FunctionalTests.OpenApi;

using System.Reflection;
using System.Runtime.CompilerServices;
using MediatR;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.Server.Databases;
using Recall.Server.Exceptions;

/// <summary>
/// Finds the endpoint handlers of the Server that can throw <see cref="ForbiddenAccessException"/>. It follows each call
/// inside the Server from the endpoint method, through the MediatR request that the method makes, to the handler of the
/// request. A call through an interface or into another assembly ends the walk.
/// </summary>
internal sealed class ForbiddenReach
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

    private readonly ModuleDefinition _module;
    private readonly ILookup<string, MethodDefinition> _handlersByRequest;
    private readonly Dictionary<MethodDefinition, bool> _throws = [];

    private ForbiddenReach(ModuleDefinition module)
    {
        _module = module;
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

    public static ForbiddenReach Of(Assembly server)
        => new(ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(server.Location))));

    public bool CanThrow(MethodInfo endpointMethod)
    {
        var start = (MethodDefinition)_module.LookupToken(endpointMethod.MetadataToken);
        var seen = new HashSet<MethodDefinition>();
        var queue = new Queue<MethodDefinition>([start]);
        while (queue.TryDequeue(out var method))
        {
            if (!seen.Add(method) || !method.HasBody || NotACheckOfTheCaller.Contains(Outermost(method.DeclaringType).FullName))
                continue;
            if (ThrowsForbidden(method))
                return true;
            foreach (var callee in Callees(method))
                queue.Enqueue(callee);
        }

        return false;
    }

    private bool ThrowsForbidden(MethodDefinition method)
    {
        if (!_throws.TryGetValue(method, out var throws))
        {
            throws = method.Body.Instructions.Any(i => i.OpCode.Code == Code.Newobj
                && i.Operand is MethodReference { DeclaringType.FullName: var type } && type == ForbiddenType);
            _throws[method] = throws;
        }

        return throws;
    }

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
