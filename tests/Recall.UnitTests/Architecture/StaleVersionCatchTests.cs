namespace Recall.UnitTests.Architecture;

using System.Reflection;
using Recall.ArchitectureFixtures;
using Recall.Server.Exceptions;
using Recall.Server.Resources;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Shouldly;

/// <summary>
/// <see cref="RaceRetryBehavior{TRequest, TResponse}"/> runs an <see cref="IRunsAgainWhenRaced"/> command again on a
/// <see cref="StaleVersionException"/>, and the exception handler of each entrypoint turns the last one into a 409. A
/// catch in other code that a request runs hides the lost race, or runs a part of the command again with the tracked
/// changes of the lost run. The rule reads each catch block and each exception filter of the IL in the code that a
/// MediatR request runs. See <c>docs/backend/concurrency.md</c>.
/// </summary>
public class StaleVersionCatchTests
{
    private static readonly string[] RequestWork =
    [
        "MediatR.IRequestHandler`1",
        "MediatR.IRequestHandler`2",
        "MediatR.INotificationHandler`1",
        "MediatR.IPipelineBehavior`2",
        "Recall.Server.Domain.IDomainEventHandler`1",
    ];

    [Test]
    public void only_the_race_retry_behavior_catches_a_stale_version()
    {
        // Act & Assert
        TypesThatCatchAStaleVersionInRequestWork(typeof(PagedList).Assembly).ShouldBe([typeof(RaceRetryBehavior<,>).FullName!],
            "Let RaceRetryBehavior run the command again: mark the command IRunsAgainWhenRaced and remove the catch. " +
            "A command with a version lets the stale version go to the caller, which gets a 409. A command that sends " +
            "a version and must run again checks it as a SeenVersion with StaleSeenVersionException.");
    }

    [Test]
    public void the_rule_finds_a_catch_and_a_filter_that_a_handler_reaches()
    {
        // Act & Assert
        TypesThatCatchAStaleVersionInRequestWork(typeof(FixtureMarker).Assembly).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.Handlers.CatchOfAStaleVersion",
            "Recall.ArchitectureFixtures.Core.Handlers.FilterOfAStaleVersion",
        ]);
    }

    private static string[] TypesThatCatchAStaleVersionInRequestWork(Assembly assembly)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        var types = module.GetTypes().ToArray();
        var reached = new HashSet<MethodDefinition>();
        var next = new Stack<MethodDefinition>(types.Where(IsRequestWork).SelectMany(type => type.Methods));
        while (next.TryPop(out var method))
        {
            if (!reached.Add(method))
                continue;
            foreach (var callee in Callees(method, module, types))
                next.Push(callee);
        }

        return reached
            .Where(method => method.HasBody && method.Body.ExceptionHandlers.Any(CatchesAStaleVersion))
            .Select(method => Outermost(method.DeclaringType).FullName)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsRequestWork(TypeDefinition type)
        => type.Interfaces.Any(i => RequestWork.Contains(i.InterfaceType.GetElementType().FullName, StringComparer.Ordinal));

    private static IEnumerable<MethodDefinition> Callees(MethodDefinition method, ModuleDefinition module, TypeDefinition[] types)
    {
        foreach (var stateMachine in method.CustomAttributes.Where(a => a.AttributeType.Name is "AsyncStateMachineAttribute" or "IteratorStateMachineAttribute"))
            if (stateMachine.ConstructorArguments[0].Value is TypeReference machine && machine.Resolve() is { } machineType)
                foreach (var moveNext in machineType.Methods)
                    yield return moveNext;

        if (!method.HasBody)
            yield break;

        foreach (var reference in method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>())
        {
            if (reference.DeclaringType.GetElementType().Scope != module || reference.Resolve() is not { } callee)
                continue;

            yield return callee;
            if (!callee.IsAbstract)
                continue;
            foreach (var implementation in types.Where(type => Extends(type, callee.DeclaringType)).SelectMany(type => type.Methods))
                if (implementation.Name == callee.Name && implementation.Parameters.Count == callee.Parameters.Count
                    || implementation.Overrides.Any(o => o.Resolve() == callee))
                    yield return implementation;
        }
    }

    private static bool Extends(TypeDefinition type, TypeDefinition baseOrInterface)
    {
        for (var current = type; current is not null; current = current.BaseType?.Resolve())
        {
            if (current.Interfaces.Any(i => i.InterfaceType.GetElementType().FullName == baseOrInterface.FullName))
                return true;
            if (current != type && current.FullName == baseOrInterface.FullName)
                return true;
            if (current.BaseType is null || current.BaseType.GetElementType().Scope != type.Module)
                return false;
        }

        return false;
    }

    private static bool CatchesAStaleVersion(ExceptionHandler handler)
    {
        if (handler.HandlerType == ExceptionHandlerType.Catch)
            return IsStaleVersion(handler.CatchType);
        if (handler.HandlerType != ExceptionHandlerType.Filter)
            return false;
        for (var instruction = handler.FilterStart; instruction is not null && instruction != handler.HandlerStart; instruction = instruction.Next)
            if (instruction.Operand is TypeReference type && IsStaleVersion(type))
                return true;
        return false;
    }

    private static bool IsStaleVersion(TypeReference? type) => type?.FullName == typeof(StaleVersionException).FullName;

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
