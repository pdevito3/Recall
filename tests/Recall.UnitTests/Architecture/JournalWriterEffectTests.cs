namespace Recall.UnitTests.Architecture;

using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.ArchitectureFixtures;
using Recall.Server.Resources;
using Shouldly;

/// <summary>
/// <c>JournalWriteRule</c> in the save sees only the tracker, so a personal access token with journal access Read passes
/// each effect outside the save: a file write or delete, a job, or a schedule. An empty save refuses nothing, so an
/// effect after a save is outside it too. A handler with such an effect calls <c>dbContext.RequireJournalWriter()</c>
/// before it. Only an enqueue in the callback of <c>SaveAndEnqueueAsync</c> is inside the save. The rule follows the
/// calls into the helpers of the Server, such as <c>RecordingWork</c>. A handler that takes <c>IPermissionGuard</c> acts
/// on the data of others by a permission, such as a delete of a user, so the journal access of the caller does not
/// apply to it. See <c>docs/multi-tenancy.md</c>, section "The journal of a person", and ADR 0023.
/// </summary>
public class JournalWriterEffectTests
{
    [Test]
    public void a_handler_with_an_effect_outside_its_save_requires_a_journal_writer_first()
    {
        // Act & Assert
        EffectsBeforeTheGuard(typeof(PagedList).Assembly).ShouldBeEmpty(
            "Call dbContext.RequireJournalWriter() first in the handler, before the file write or delete, the job, or the " +
            "schedule. JournalWriteRule refuses only a save that changes a journal row, and only at that save.");
    }

    [Test]
    public void rule_finds_an_effect_before_the_guard_also_in_a_helper()
    {
        // Act & Assert
        EffectsBeforeTheGuard(typeof(FixtureMarker).Assembly).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.JournalWriterEffects.DeletesAFileAfterTheSave/Handler",
            "Recall.ArchitectureFixtures.Core.JournalWriterEffects.DeletesAFileBeforeTheGuard/Handler",
            "Recall.ArchitectureFixtures.Core.JournalWriterEffects.WritesAFileInAHelper/Handler",
        ]);
    }

    private static string[] EffectsBeforeTheGuard(Assembly assembly)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        var flow = new EffectFlow();
        return module.GetTypes()
            .Where(IsRequestHandler)
            .Where(handler => !TakesAPermissionGuard(handler))
            .Where(handler => handler.Methods.FirstOrDefault(m => m.Name == "Handle" && m.HasBody) is { } handle
                && flow.ReachesAnEffectFirst(handle))
            .Select(handler => handler.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Walks the branches of a method from its start. A path stops at a guard, and at a call of a method whose each path
    /// passes one. A path that meets an effect first, also in a method that it calls or a lambda that it
    /// passes, such as the work of a lock, is a break. An async method is its state machine: the walk starts in the state
    /// of a first run, so it skips the jumps to the code after an await, and a wait at an await is no exit.
    /// </summary>
    private sealed class EffectFlow
    {
        private readonly Dictionary<MethodDefinition, (bool EffectFirst, bool EachPathStops)> _known = [];

        public bool ReachesAnEffectFirst(MethodDefinition method) => Summary(method).EffectFirst;

        private (bool EffectFirst, bool EachPathStops) Summary(MethodDefinition method)
        {
            if (_known.TryGetValue(method, out var known))
                return known;

            _known[method] = (false, false);
            var summary = Walk(method);
            _known[method] = summary;
            return summary;
        }

        private (bool EffectFirst, bool EachPathStops) Walk(MethodDefinition method)
        {
            var (body, stateLocal) = BodyAndStateLocal(method);
            if (body.Count == 0)
                return (false, false);

            var reachesAnExit = false;
            var seen = new HashSet<Instruction>();
            var next = new Stack<Instruction>([body[0]]);
            while (next.TryPop(out var instruction))
            {
                if (!seen.Add(instruction))
                    continue;
                if (instruction.Operand is MethodReference called)
                {
                    var step = Step(called);
                    if (step == Kind.Effect)
                        return (true, false);
                    if (step == Kind.Stop)
                        continue;
                    if (called.Name is "AwaitUnsafeOnCompleted" or "AwaitOnCompleted")
                        continue;
                }

                if (instruction.OpCode.Code == Code.Ret)
                    reachesAnExit = true;
                foreach (var successor in Successors(instruction, stateLocal))
                    next.Push(successor);
            }

            return (false, !reachesAnExit);
        }

        private enum Kind
        {
            Pass,
            Stop,
            Effect,
        }

        private Kind Step(MethodReference method)
        {
            if (method.Name == "RequireJournalWriter")
                return Kind.Stop;
            if (IsEffect(method))
                return Kind.Effect;
            if (method.DeclaringType.Scope is not ModuleDefinition || method.Resolve() is not { HasBody: true } definition
                || IsOutOfScope(definition))
                return Kind.Pass;
            var (effectFirst, eachPathStops) = Summary(definition);
            return effectFirst ? Kind.Effect : eachPathStops ? Kind.Stop : Kind.Pass;
        }

        private static IEnumerable<Instruction> Successors(Instruction instruction, VariableDefinition? stateLocal)
        {
            IEnumerable<Instruction> targets = instruction.Operand switch
            {
                Instruction target => [target],
                Instruction[] cases => cases,
                _ => [],
            };
            // A branch on the state of a state machine jumps to the code after an await, or skips a finally on a wait
            if (instruction.OpCode.FlowControl == FlowControl.Cond_Branch && TestsTheState(instruction, stateLocal))
                targets = [];
            return instruction.OpCode.FlowControl switch
            {
                FlowControl.Branch => targets,
                FlowControl.Cond_Branch => instruction.Next is null ? targets : targets.Append(instruction.Next),
                FlowControl.Return or FlowControl.Throw => [],
                _ => instruction.Next is null ? [] : [instruction.Next],
            };
        }

        private const int InstructionsBeforeAStateBranch = 3;

        private static bool TestsTheState(Instruction branch, VariableDefinition? stateLocal)
        {
            if (stateLocal is null)
                return false;
            var previous = branch.Previous;
            for (var i = 0; i < InstructionsBeforeAStateBranch && previous is not null; i++, previous = previous.Previous)
            {
                if (previous.OpCode.Code is Code.Ldloc_0 && stateLocal.Index == 0
                    || previous.OpCode.Code is Code.Ldloc or Code.Ldloc_S && previous.Operand == stateLocal)
                    return true;
                if (previous.OpCode.FlowControl is not FlowControl.Next)
                    return false;
            }

            return false;
        }

        private static (Mono.Collections.Generic.Collection<Instruction> Body, VariableDefinition? StateLocal) BodyAndStateLocal(MethodDefinition method)
        {
            var body = BodyOf(method);
            var state = body.FirstOrDefault(i => i is { OpCode.Code: Code.Ldfld, Operand: FieldReference { Name: "<>1__state" } });
            var stateLocal = state?.Next switch
            {
                { OpCode.Code: Code.Stloc_0 } => BodyMethod(method).Body.Variables[0],
                { OpCode.Code: Code.Stloc or Code.Stloc_S, Operand: VariableDefinition local } => local,
                _ => null,
            };
            return (body, stateLocal);
        }

        private static bool IsOutOfScope(MethodDefinition method)
            => method.DeclaringType.FullName is "Recall.Server.Resources.Storage.FileStore" or "Recall.Server.Databases.AppDbContext"
               || IsSaveAndEnqueueCallback(method);

        private static bool IsSaveAndEnqueueCallback(MethodDefinition method)
            => method.Parameters.Any(p => p.ParameterType.FullName == "Recall.Server.Resources.Jobs.JobEnqueuer");

        private static bool IsEffect(MethodReference method)
        {
            var type = method.DeclaringType.GetElementType().FullName;
            return type == "Recall.Server.Resources.Storage.FileStore" && method.Name is "WriteAsync" or "Delete" or "DeleteUnder"
                   || type.StartsWith("BackWave.", StringComparison.Ordinal)
                   && (method.Name.StartsWith("Enqueue", StringComparison.Ordinal)
                       || method.Name.StartsWith("Upsert", StringComparison.Ordinal)
                       || method.Name.StartsWith("Schedule", StringComparison.Ordinal)
                       || method.Name.StartsWith("Remove", StringComparison.Ordinal)
                       || method.Name.StartsWith("Cancel", StringComparison.Ordinal)
                       || method.Name.StartsWith("Requeue", StringComparison.Ordinal));
        }
    }

    private static bool IsRequestHandler(TypeDefinition type)
        => type is { IsClass: true, IsAbstract: false }
           && type.Interfaces.Any(i => i.InterfaceType.GetElementType().FullName.StartsWith("MediatR.IRequestHandler`", StringComparison.Ordinal));

    private static bool TakesAPermissionGuard(TypeDefinition handler)
        => handler.Methods.Where(m => m.IsConstructor).SelectMany(m => m.Parameters)
            .Any(p => p.ParameterType.FullName == "Recall.Server.Domain.Users.IPermissionGuard");

    /// <summary>The method that holds the body: the <c>MoveNext</c> of the state machine of an async method.</summary>
    private static MethodDefinition BodyMethod(MethodDefinition method)
    {
        var machine = method.CustomAttributes
            .FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.AsyncStateMachineAttribute")
            ?.ConstructorArguments[0].Value as TypeReference;
        return machine?.Resolve()?.Methods.FirstOrDefault(m => m.Name == "MoveNext") ?? method;
    }

    private static Mono.Collections.Generic.Collection<Instruction> BodyOf(MethodDefinition method)
    {
        var body = BodyMethod(method);
        return body.HasBody ? body.Body.Instructions : [];
    }
}
