namespace Recall.UnitTests.Architecture;

using System.Reflection;
using BackWave.Jobs;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.ArchitectureFixtures;
using Recall.Server.Resources;
using Shouldly;

/// <summary>
/// <c>JobFailureFilter</c> keeps only the type of the exception of a job, because the message can hold user text. A log
/// line of job code is outside the filter, so it logs <c>exception.GetType().Name</c>: not the exception, not its
/// message, and not the exception as a property or in an interpolated text. A method may log a
/// <c>JobFailureException</c> that it makes, which keeps the type and the stack frames and no message, as the filter
/// does. Job code is each type in a <c>Jobs</c> namespace and each type with a <c>[Job]</c>, but a hosted service. A
/// hosted service, such as a watch of the job store, runs outside a BackWave job, so its catch logs the exception as
/// <c>docs/backend/feature-telemetry.md</c> asks. See <c>docs/backend/background-jobs.md</c>, rule 6.
/// </summary>
public class JobLogTests
{
    private const int InstructionsBeforeAToString = 6;

    [Test]
    public void job_code_logs_the_type_of_an_exception_and_not_the_exception()
    {
        // Act & Assert
        ExceptionLogs(typeof(PagedList).Assembly, "Recall.Server").ShouldBeEmpty(
            "Log exception.GetType().Name as {FaultType}, and do not pass the exception, its Message, its ToString, or the exception as " +
            "a property to the log. To keep the stack frames, log new JobFailureException(exception). BackWave keeps only " +
            "the type, because the message can hold user text.");
    }

    [Test]
    public void rule_finds_an_exception_and_a_message_in_a_log_of_job_code()
    {
        // Act & Assert
        ExceptionLogs(typeof(FixtureMarker).Assembly, FixtureMarker.RootNamespace).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.AddsTheExceptionToAText: Exception.ToString",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.InterpolatesTheException: an exception in an interpolated text",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.LogsTheException: ILogger.Warning(Exception, ...)",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.LogsTheExceptionAsAProperty: ILogger.Warning(..., Exception)",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.LogsTheMessage: Exception.Message",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.LogsTheTextOfTheException: Exception.ToString",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.LogsThroughTheStaticLog: Log.Warning(Exception, ...)",
            "Recall.ArchitectureFixtures.Domain.Things.Jobs.WritesTheExceptionAtALevel: ILogger.Write(Exception, ...)",
        ]);
    }

    private static string[] ExceptionLogs(Assembly assembly, string rootNamespace)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        var jobTypes = module.Types.Where(type => IsJobCode(type, rootNamespace)).ToHashSet();
        return module.GetTypes()
            .Where(type => jobTypes.Contains(Outermost(type)))
            .SelectMany(type => type.Methods.Where(m => m.HasBody).SelectMany(Problems)
                .Select(problem => $"{Outermost(type).FullName}: {problem}"))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static IEnumerable<string> Problems(MethodDefinition method)
    {
        var body = method.Body.Instructions;
        var makesAFailure = body.Any(i => i.OpCode.Code == Code.Newobj
            && i.Operand is MethodReference { DeclaringType.FullName: "Recall.Server.Resources.Jobs.JobFailureException" });
        return body.Where(i => i.Operand is MethodReference)
            .Select(i => Problem((MethodReference)i.Operand, makesAFailure)
                         ?? (IsToString((MethodReference)i.Operand) && ReadsAnExceptionBefore(method, i) ? "Exception.ToString" : null))
            .OfType<string>();
    }

    private static bool IsToString(MethodReference method)
        => method.Name == "ToString" && method.Parameters.Count == 0 && method.HasThis;

    private static bool ReadsAnExceptionBefore(MethodDefinition method, Instruction call)
    {
        var previous = call.Previous;
        for (var i = 0; i < InstructionsBeforeAToString && previous is not null; i++, previous = previous.Previous)
            if (TypeLoadedBy(method, previous) is { } type && IsException(type))
                return true;
        return false;
    }

    private static TypeReference? TypeLoadedBy(MethodDefinition method, Instruction instruction)
    {
        var offset = method.HasThis ? 1 : 0;
        return instruction.OpCode.Code switch
        {
            Code.Ldloc_0 => method.Body.Variables[0].VariableType,
            Code.Ldloc_1 => method.Body.Variables[1].VariableType,
            Code.Ldloc_2 => method.Body.Variables[2].VariableType,
            Code.Ldloc_3 => method.Body.Variables[3].VariableType,
            Code.Ldloc or Code.Ldloc_S => ((VariableDefinition)instruction.Operand).VariableType,
            Code.Ldarg_0 or Code.Ldarg_1 or Code.Ldarg_2 or Code.Ldarg_3
                when instruction.OpCode.Code - Code.Ldarg_0 - offset is var index && index >= 0 => method.Parameters[index].ParameterType,
            Code.Ldarg or Code.Ldarg_S => ((ParameterDefinition)instruction.Operand).ParameterType,
            Code.Ldfld or Code.Ldsfld => ((FieldReference)instruction.Operand).FieldType,
            _ => null,
        };
    }

    private static bool IsJobCode(TypeDefinition type, string rootNamespace)
        => type.Namespace.StartsWith(rootNamespace + ".", StringComparison.Ordinal)
           && !IsHostedService(type)
           && (type.Namespace.EndsWith(".Jobs", StringComparison.Ordinal)
               || type.CustomAttributes.Any(IsJobAttribute)
               || type.Methods.Any(m => m.CustomAttributes.Any(IsJobAttribute)));

    private static bool IsJobAttribute(CustomAttribute attribute) => attribute.AttributeType.FullName == typeof(JobAttribute).FullName;

    private static string? Problem(MethodReference method, bool makesAFailure)
    {
        var logger = method.DeclaringType.FullName is "Serilog.ILogger" or "Serilog.Log";
        if (logger && !makesAFailure && method.Parameters.Any(p => p.ParameterType.FullName == "System.Exception"))
            return $"{method.DeclaringType.Name}.{method.Name}(Exception, ...)";
        var exceptionArgument = method is GenericInstanceMethod generic && generic.GenericArguments.Any(IsException);
        if (logger && exceptionArgument)
            return $"ILogger.{method.Name}(..., Exception)";
        if (exceptionArgument && method.DeclaringType.Name == "DefaultInterpolatedStringHandler")
            return "an exception in an interpolated text";
        if (method.Name == "get_Message" && IsException(method.DeclaringType))
            return "Exception.Message";
        return null;
    }

    private static bool IsHostedService(TypeDefinition type)
    {
        for (var current = type; current is not null; current = current.BaseType?.Resolve())
            if (current.Interfaces.Any(i => i.InterfaceType.FullName == "Microsoft.Extensions.Hosting.IHostedService"))
                return true;
        return false;
    }

    private static bool IsException(TypeReference type)
    {
        for (var current = type.Resolve(); current is not null; current = current.BaseType?.Resolve())
            if (current.FullName == "System.Exception")
                return true;
        return false;
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
