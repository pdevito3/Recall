namespace Recall.UnitTests.Architecture;

using System.ComponentModel;
using System.Reflection;
using BackWave.Jobs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Hosting;
using Recall.Server.Databases;
using Recall.Server.Domain.Users;
using Recall.Server.Resources;
using Recall.Server.Resources.Entrypoints.Http;
using ModelContextProtocol.Server;
using Mono.Cecil;
using Mono.Cecil.Cil;

/// <summary>
/// Sorts the types of one assembly into core, adapters, and the shared plumbing, and finds the types that break a
/// boundary rule. The rules read the IL with Mono.Cecil, so they see a dependency in a method
/// body, an attribute argument, or a generic constraint, not only in a signature. A nested type, such as the state
/// machine of an async method, belongs to its outermost type, so a result names only top-level types.
/// <list type="bullet">
/// <item>The shared plumbing is the <c>Resources.Entrypoints</c> namespaces under the root namespace.</item>
/// <item>The composition root wires the core to the entrypoints, so it sees both: <c>Program</c> in the global
/// namespace, and the types that the scope names.</item>
/// <item>Each other type under the root namespace is core.</item>
/// </list>
/// </summary>
/// <param name="assembly">The assembly to scan.</param>
/// <param name="rootNamespace">The root namespace of the assembly. A type outside it is not core.</param>
/// <param name="compositionRoot">The full names of the types that wire the host, outside the global namespace.</param>
/// <param name="allowedTransportTypes">The full names of the transport types that core can use.</param>
public sealed class BoundaryScanner(
    Assembly assembly,
    string rootNamespace,
    IEnumerable<string>? compositionRoot = null,
    IEnumerable<string>? allowedTransportTypes = null)
{
    /// <summary>The namespaces of the transport libraries. Only an adapter or the shared plumbing can use them.</summary>
    public static readonly string[] TransportNamespaces =
    [
        "Microsoft.AspNetCore.Http",
        "Microsoft.AspNetCore.Mvc",
        "Microsoft.AspNetCore.OpenApi",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.OpenApi",
        "Asp.Versioning",
        "Swashbuckle",
        "ModelContextProtocol",
    ];

    private static readonly string[] PermissionCheckTypes =
        [typeof(Caller).FullName!, typeof(IPermissionGuard).FullName!, typeof(JournalOwnerExtensions).FullName!];

    private readonly Assembly _assembly = assembly;
    private readonly string _rootNamespace = rootNamespace;
    private readonly string _sharedPlumbing = rootNamespace + ".Resources.Entrypoints";
    private readonly HashSet<string> _compositionRoot = (compositionRoot ?? []).ToHashSet(StringComparer.Ordinal);
    private readonly HashSet<string> _allowedTransportTypes = (allowedTransportTypes ?? []).ToHashSet(StringComparer.Ordinal);
    // Cecil reads the method bodies on demand, so the module stays open. It reads from memory, so no file stays open.
    private readonly ModuleDefinition _module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));

    private readonly Lazy<ModuleDefinition> _moduleWithPdb = new(() => ModuleDefinition.ReadModule(
        new MemoryStream(File.ReadAllBytes(assembly.Location)),
        new ReaderParameters
        {
            ReadSymbols = true,
            SymbolStream = new MemoryStream(File.ReadAllBytes(Path.ChangeExtension(assembly.Location, ".pdb"))),
        }));

    /// <summary>The database. Only a handler or a service can use it, so an adapter must send a MediatR request.</summary>
    public string[] DatabaseNamespaces =>
    [
        _rootNamespace + ".Databases",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Data.Sqlite",
    ];

    /// <summary>Rule 1: the core types that use a transport library.</summary>
    public string[] CoreThatUsesATransport()
        => TypesWithDependencyOnAny(CoreTypes(), TransportNamespaces, _allowedTransportTypes);

    public string[] CoreThatUsesAnEntrypoint()
    {
        var entrypoints = AdapterNames().Append(_sharedPlumbing).ToArray();
        return TypesWithDependencyOnAny(CoreTypes(), entrypoints, []);
    }

    /// <summary>Rule 3: the adapters and the shared plumbing that use the database.</summary>
    public string[] AdaptersThatUseTheDatabase()
    {
        var adapterNames = AdapterNames();
        var adaptersAndPlumbing = AllTypes().Where(t =>
            adapterNames.Contains(Outermost(t).FullName) || IsSharedPlumbing(Outermost(t)));
        return TypesWithDependencyOnAny(adaptersAndPlumbing, DatabaseNamespaces, []);
    }

    /// <summary>
    /// Rule 4: the core types that create an <see cref="IRunsAgainWhenRaced"/> request. A run again discards each
    /// tracked change of the DI scope, so only an entrypoint sends one. The copy method of a record request does not
    /// count.
    /// </summary>
    public string[] CoreThatCreatesARunAgainRequest()
        => CoreTypes()
            .Where(type => !IsBackgroundEntrypoint(Outermost(type)))
            .Where(type => type.Methods
                .Where(method => method.HasBody && method.Name != "<Clone>$")
                .SelectMany(method => method.Body.Instructions)
                .Any(CreatesARunAgainRequest))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

    public string[] TypesThatUseAny(params string[] prefixes)
        => TypesWithDependencyOnAny(
            AllTypes().Where(type => Outermost(type).Namespace is var ns
                && (ns == _rootNamespace || ns.StartsWith(_rootNamespace + ".", StringComparison.Ordinal))),
            prefixes,
            []);

    /// <summary>
    /// Rule 5: the HTTP endpoints out of place or out of shape. An endpoint is a public sealed <c>[Feature]Endpoint</c>
    /// in <c>Features/[Feature]/[Feature].Http.cs</c>, next to the static class <c>[Feature]</c> in
    /// <c>[Feature].cs</c> of the same namespace. Each method or lambda that it maps to a route returns a <c>Task</c> of
    /// a typed result, so that OpenAPI reads each status from the type. The file of a type comes from the sequence
    /// points of the PDB.
    /// </summary>
    public string[] EndpointFaults()
    {
        var found = new List<string>();
        foreach (var (definition, type) in TopLevelAdapters().Where(a => typeof(IEndpoint).IsAssignableFrom(a.Type)))
        {
            found.AddRange(AdapterPlaceProblems(definition, type, "Endpoint", ".Http.cs"));
            if (!type.IsSealed)
                found.Add($"{type.FullName}: make the endpoint sealed");
            foreach (var handler in HandlersOf(definition, type))
            {
                var result = handler.ReturnType.IsGenericType && handler.ReturnType.GetGenericTypeDefinition() == typeof(Task<>)
                    ? handler.ReturnType.GetGenericArguments()[0]
                    : null;
                if (result is null || result == typeof(IResult) || !typeof(IResult).IsAssignableFrom(result))
                    found.Add($"{type.FullName}: make {NameOf(handler)} return a Task of a typed result, such as Task<Ok<TDto>> or Task<Results<Ok<TDto>, NotFound>>");
            }
        }
        return found.Order(StringComparer.Ordinal).ToArray();
    }

    private const BindingFlags DeclaredMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static IEnumerable<MethodInfo> HandlersOf(TypeDefinition definition, Type type)
        => type.GetMethods(DeclaredMethods).Where(m => m.Name == "Handle").Concat(DelegatesMadeInMap(definition, type)).Distinct();

    private static readonly HashSet<string> RouteMaps = ["Map", "MapGet", "MapPost", "MapPut", "MapDelete", "MapPatch", "MapMethods", "MapFallback"];

    private static IEnumerable<MethodInfo> DelegatesMadeInMap(TypeDefinition definition, Type type)
        => definition.Methods.Where(m => m.HasBody && (m.Name == nameof(IEndpoint.Map) || m.Name.EndsWith("." + nameof(IEndpoint.Map), StringComparison.Ordinal)))
            .SelectMany(m => m.Body.Instructions)
            .Where(i => i.OpCode.Code is Code.Ldftn or Code.Ldvirtftn && IsPassedToARouteMap(i))
            .Select(i => ((MethodReference)i.Operand).Resolve())
            .OfType<MethodDefinition>()
            .Where(method => method.Module == definition.Module)
            .Select(method => type.Module.ResolveMethod(method.MetadataToken.ToInt32()))
            .OfType<MethodInfo>();

    /// <summary>
    /// The delegate goes straight into the route map: <c>ldftn; newobj</c>, then <c>dup; stsfld</c> when the compiler
    /// caches a lambda, then the call. A delegate kept in a local or passed to another call is not a route handler.
    /// </summary>
    private static bool IsPassedToARouteMap(Instruction loadFunction)
    {
        var next = loadFunction.Next;
        if (next?.OpCode.Code is not Code.Newobj)
            return false;
        next = next.Next;
        if (next?.OpCode.Code is Code.Dup && next.Next?.OpCode.Code is Code.Stsfld)
            next = next.Next.Next;
        return next?.OpCode.Code is Code.Call or Code.Callvirt && RouteMaps.Contains(((MethodReference)next.Operand).Name);
    }

    private static string NameOf(MethodInfo handler)
    {
        var localFunction = handler.Name.IndexOf("g__", StringComparison.Ordinal);
        if (localFunction >= 0)
            return handler.Name[(localFunction + 3)..handler.Name.IndexOf('|', localFunction)];
        return handler.Name.StartsWith('<') ? "the lambda of Map" : handler.Name;
    }

    /// <summary>
    /// Rule 6: the MCP tool types out of place or out of shape. A tool type is a public static <c>[Feature]Tool</c> in
    /// <c>Features/[Feature]/[Feature].Mcp.cs</c>, next to <c>[Feature].cs</c>. Each tool gives structured content, has a
    /// description, describes each parameter that the client fills, and returns one object, not a list, so that the
    /// output schema is an object.
    /// </summary>
    public string[] ToolFaults()
    {
        var found = new List<string>();
        foreach (var (definition, type) in TopLevelAdapters().Where(a => a.Type.IsDefined(typeof(McpServerToolTypeAttribute))))
        {
            found.AddRange(AdapterPlaceProblems(definition, type, "Tool", ".Mcp.cs"));
            if (!type.IsAbstract || !type.IsSealed)
                found.Add($"{type.FullName}: make the tool type a static class");
            foreach (var tool in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                         .Where(m => m.IsDefined(typeof(McpServerToolAttribute))))
            {
                var name = $"{type.FullName}.{tool.Name}";
                if (!tool.GetCustomAttribute<McpServerToolAttribute>()!.UseStructuredContent)
                    found.Add($"{name}: set UseStructuredContent = true on [McpServerTool]");
                if (!tool.IsDefined(typeof(DescriptionAttribute)))
                    found.Add($"{name}: add [Description] to the tool");
                foreach (var parameter in tool.GetParameters().Where(p => !IsBoundBySdkOrSender(p.ParameterType) && !p.IsDefined(typeof(DescriptionAttribute))))
                    found.Add($"{name}: add [Description] to the parameter {parameter.Name}");
                if (IsList(ResultOf(tool.ReturnType)))
                    found.Add($"{name}: return one object, such as McpPage<TDto>, not a list");
            }
        }
        return found.Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Rule 7: the route parameters of an ID that have a constraint, such as <c>{id:int}</c>. A constraint turns a bad
    /// ID into a 404 of the router, not the 404 of the handler with its problem details. The rule reads each route
    /// template that an endpoint loads as a string.
    /// </summary>
    public string[] RouteIdsWithAConstraint()
        => AllTypes()
            .Where(t => AdapterNames().Contains(Outermost(t).FullName))
            .SelectMany(t => t.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
            .Select(i => i.Operand as string)
            .OfType<string>()
            .Where(text => text.StartsWith('/'))
            .Distinct(StringComparer.Ordinal)
            .Where(route => RoutePatternFactory.Parse(route).Parameters.Any(p => IsIdName(p.Name) && p.ParameterPolicies.Count > 0))
            .Order(StringComparer.Ordinal)
            .ToArray();
    /// <summary>
    /// Rule 8: the request handlers that read a <c>DbSet</c> of the context before their first permission check. A
    /// permission check is a <c>Require*</c> method of <c>Caller</c>, <c>IPermissionGuard</c>, or
    /// <c>JournalOwnerExtensions</c> (<c>RequireJournalOwner</c>, <c>RequireJournalWriter</c>), or a method of the
    /// assembly that calls one. A handler with no check is not in the rule.
    /// The result names the top-level type of the handler.
    /// </summary>
    public string[] HandlersThatQueryBeforeTheCheck()
    {
        var checks = PermissionChecks();
        return AllTypes()
            .Where(IsRequestHandler)
            .Where(handler => handler.Methods.Where(m => m.Name == "Handle").Any(handle =>
            {
                var body = BodyOf(handle).ToList();
                var check = body.FindIndex(i => CallsAny(i, checks));
                return check > 0 && body.Take(check).Any(ReadsADbSet);
            }))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Rule 9: the adapters that use <see cref="Caller"/> or <see cref="IPermissionGuard"/>. The handler checks the
    /// permission, so each entrypoint gets the same check.
    /// </summary>
    public string[] AdaptersThatCheckAPermission()
        => TypesWithDependencyOnAny(AdapterTypes(), PermissionCheckTypes, []);

    /// <summary>
    /// Rule 10: the adapters with a catch or a filter block. The exception handler of the entrypoint maps each domain
    /// exception to a response, so each entrypoint gives the same response. The catch that the compiler adds to the
    /// state machine of an async method, or for an <c>await using</c>, does not count.
    /// </summary>
    public string[] AdaptersThatCatch()
        => AdapterTypes()
            .Where(type => type.Methods.Any(method => method.HasBody && method.Body.ExceptionHandlers.Any(handler =>
                handler.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter
                && !IsAsyncMachineCatch(handler) && !IsAwaitUsingCatch(handler))))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Rule 11: the handlers of an <see cref="IRunsAgainWhenRaced"/> request that can save more than one time in a run.
    /// A run again discards the tracked changes of the lost run, so a first save that committed would run again with
    /// the second. The handler makes each change, then saves one time. A save counts when the control flow can reach
    /// another save after it, also in a loop, and a call of a method or a lambda of the handler that saves counts as a
    /// save. Saves on separate paths are one save in a run. A save inside a try whose catch takes each exception
    /// cannot run the command again, so it does not count.
    /// </summary>
    public string[] RunAgainHandlersThatSaveMoreThanOnce()
        => RequestHandlers()
            .Where(handler => HandledRequests(handler).Any(r => RunAgainRequest(r) is not null))
            .Where(SavesMoreThanOnceInARun)
            .Select(handler => handler.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Rule 12: the handlers that take a root lock more than one time. A second lock while the first is held can
    /// deadlock with a request that takes them in the other order, and a second lock after the first is free loses
    /// what the first one guarded.
    /// </summary>
    public string[] HandlersThatTakeMoreThanOneLock()
        => RequestHandlers()
            .Where(handler => CallSites(handler, TakesARootLock) > 1)
            .Select(handler => handler.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Rule 13: the core types that create a request whose handler takes a root lock. MediatR runs the handler in the
    /// scope and the transaction of the sender, so a sender that holds a lock or an open transaction waits on itself.
    /// Only an entrypoint sends such a request. The request type itself, such as its copy method, does not count.
    /// </summary>
    public string[] CoreThatCreatesALockingRequest()
    {
        var locking = RequestHandlers()
            .Where(handler => CallSites(handler, TakesARootLock) > 0)
            .SelectMany(HandledRequests)
            .Select(r => r.FullName)
            .ToHashSet(StringComparer.Ordinal);
        return CoreTypes()
            .Where(type => type.Methods
                .Where(method => method.HasBody && method.Name != "<Clone>$")
                .SelectMany(method => method.Body.Instructions)
                .Any(i => CreatedType(i) is { } created && locking.Contains(created.FullName)
                    && created.Resolve() is { } request && Outermost(request) != Outermost(type)))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Rule 14: the effects that leave the process before the save of an <see cref="IRunsAgainWhenRaced"/> handler: a
    /// Serilog write, a metric, an <c>HttpClient</c> call, or an enqueue of a job. A lost race runs the handler again
    /// from the start, so each such effect runs one time for each run. An effect counts when a save can follow it in
    /// the same method, so a log on a path that returns with no save is fine. Each result is the handler and the call.
    /// </summary>
    public string[] RunAgainHandlersWithAnEffectBeforeTheSave()
        => RequestHandlers()
            .Where(handler => HandledRequests(handler).Any(r => RunAgainRequest(r) is not null))
            .SelectMany(handler => MethodsOf(handler)
                .Select(BodyOf)
                .SelectMany(EffectsBeforeASave)
                .Select(effect => $"{handler.FullName}: {effect.DeclaringType.Name}.{effect.Name}"))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Rule 15: a <c>SavingChanges</c> or <c>SavedChanges</c> hook, of a <c>SaveChangesInterceptor</c> or of a handler of
    /// the events of a context, that saves or runs <c>ExecuteUpdate</c> or <c>ExecuteDelete</c>. The hook runs inside
    /// the turn of the save in the writer line, so a second write waits on the first, and both fail when the time
    /// limit ends. A method of the same type that the hook calls counts too. Each result is the type and the hook.
    /// </summary>
    public string[] SaveHooksThatWrite()
    {
        var hooks = AllTypes()
            .SelectMany(type => type.Methods
                .Where(m => m.HasBody && IsInterceptor(type) && IsSaveHookName(m.Name))
                .Concat(type.Methods.Where(m => m.HasBody).SelectMany(SubscribedSaveHooks)));
        return hooks
            .Where(hook => ReachableInType(hook).Any(method => BodyOf(method).Any(IsWrite)))
            .Select(hook => $"{Outermost(hook.DeclaringType).FullName}.{hook.Name}")
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The top-level adapter types.</summary>
    public HashSet<string> AdapterNames()
        => AllTypes()
            .Where(t => t.DeclaringType is null && IsAdapter(t))
            .Select(t => t.FullName)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The top-level core types.</summary>
    public HashSet<string> CoreNames()
        => CoreTypes().Select(t => Outermost(t).FullName).ToHashSet(StringComparer.Ordinal);

    /// <summary>A job or a hosted service starts its own DI scope and sends the command first, so a run again discards nothing.</summary>
    private bool IsBackgroundEntrypoint(TypeDefinition type)
    {
        var reflected = _assembly.GetType(type.FullName.Replace('/', '+'));
        return reflected is not null
            && (typeof(BackgroundService).IsAssignableFrom(reflected)
                || reflected.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Any(method => method.IsDefined(typeof(JobAttribute))));
    }

    private IEnumerable<(TypeDefinition Definition, Type Type)> TopLevelAdapters()
        => AllTypes()
            .Where(t => t.DeclaringType is null && IsAdapter(t))
            .Select(t => (t, _assembly.GetType(t.FullName)!));

    private IEnumerable<string> AdapterPlaceProblems(TypeDefinition definition, Type type, string suffix, string fileSuffix)
    {
        if (!type.IsPublic)
            yield return $"{type.FullName}: make the adapter public";
        if (!type.Name.EndsWith(suffix, StringComparison.Ordinal))
        {
            yield return $"{type.FullName}: name the adapter [Feature]{suffix}";
            yield break;
        }

        var feature = type.Name[..^suffix.Length];
        var file = SourceFileOf(definition);
        var folder = $"/Features/{feature}/";
        if (file is null || !file.EndsWith(folder + feature + fileSuffix, StringComparison.Ordinal))
            yield return $"{type.FullName}: move the adapter to Features/{feature}/{feature}{fileSuffix}";

        var featureType = AllTypes().FirstOrDefault(t => t.DeclaringType is null && t.FullName == $"{type.Namespace}.{feature}");
        var featureFile = featureType is null ? null : SourceFileOf(featureType);
        if (featureFile is null || !featureFile.EndsWith(folder + feature + ".cs", StringComparison.Ordinal))
            yield return $"{type.FullName}: put the static class {feature} with its request and handler in Features/{feature}/{feature}.cs, in the namespace {type.Namespace}";
    }

    private string? SourceFileOf(TypeDefinition type) => SourceFileOf(type.FullName);

    /// <summary>
    /// The source file of a top-level type: the document of the first sequence point of a method of the type or of a
    /// nested type, such as the handler of a feature class. Null for a type with no method body.
    /// </summary>
    public string? SourceFileOf(string fullName)
        => _moduleWithPdb.Value.GetType(fullName) is { } type ? DocumentOf(type)?.Replace('\\', '/') : null;

    private static string? DocumentOf(TypeDefinition type)
        => type.Methods
               .Select(m => m.DebugInformation.SequencePoints.FirstOrDefault()?.Document.Url)
               .FirstOrDefault(url => url is not null)
           ?? type.NestedTypes.Select(DocumentOf).FirstOrDefault(url => url is not null);

    private static bool IsBoundBySdkOrSender(Type type)
        => type == typeof(CancellationToken)
           || type == typeof(IServiceProvider)
           || type.Namespace is { } ns && (ns == "MediatR" || ns.StartsWith("ModelContextProtocol", StringComparison.Ordinal));

    private static Type ResultOf(Type type)
        => type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>) || type.GetGenericTypeDefinition() == typeof(ValueTask<>))
            ? type.GetGenericArguments()[0]
            : type;

    private static bool IsList(Type type) => type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type);

    private static bool IsIdName(string name)
        => name.Equals("id", StringComparison.OrdinalIgnoreCase)
           || name.Equals("identifier", StringComparison.OrdinalIgnoreCase)
           || name.EndsWith("Id", StringComparison.Ordinal);

    private IEnumerable<TypeDefinition> AdapterTypes()
    {
        var adapterNames = AdapterNames();
        return AllTypes().Where(t => adapterNames.Contains(Outermost(t).FullName));
    }

    // The state machine of an async method catches each exception and gives it to the builder of the task
    private static bool IsAsyncMachineCatch(ExceptionHandler handler)
    {
        for (var instruction = handler.HandlerStart; instruction is not null && instruction != handler.HandlerEnd; instruction = instruction.Next)
            if (instruction.Operand is MethodReference { Name: "SetException" } method
                && method.DeclaringType.Namespace == "System.Runtime.CompilerServices")
                return true;
        return false;
    }

    // An await using keeps the exception of its body in a variable, and throws it again after DisposeAsync. A catch
    // with no type in C# pops the exception instead
    private static bool IsAwaitUsingCatch(ExceptionHandler handler)
    {
        if (handler.CatchType?.FullName != typeof(object).FullName || handler.HandlerStart.OpCode.Code == Code.Pop)
            return false;
        for (var instruction = handler.HandlerStart; instruction is not null && instruction != handler.HandlerEnd; instruction = instruction.Next)
            if (instruction.OpCode.Code is Code.Call or Code.Callvirt or Code.Newobj)
                return false;
        return true;
    }

    private bool IsAdapter(TypeDefinition type)
    {
        var reflected = _assembly.GetType(type.FullName.Replace('/', '+'));
        if (reflected is null || !reflected.IsClass)
            return false;
        return typeof(IEndpoint).IsAssignableFrom(reflected)
            || reflected.IsDefined(typeof(McpServerToolTypeAttribute));
    }

    // A struct is also built in place, with call .ctor or initobj. A class calls the .ctor of its base with call. A
    // with expression calls the copy method of the record.
    private static bool CreatesARunAgainRequest(Instruction instruction) => instruction switch
    {
        { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference { Name: "<Clone>$" } clone }
            => RunAgainRequest(clone.DeclaringType) is not null,
        { OpCode.Code: Code.Newobj, Operand: MethodReference constructor }
            => RunAgainRequest(constructor.DeclaringType) is not null,
        { OpCode.Code: Code.Call, Operand: MethodReference { Name: ".ctor" } constructor }
            => RunAgainRequest(constructor.DeclaringType) is { IsValueType: true },
        { OpCode.Code: Code.Initobj, Operand: TypeReference type } => RunAgainRequest(type) is not null,
        _ => false,
    };

    private static Type? RunAgainRequest(TypeReference type)
    {
        var assemblyName = type.Scope switch
        {
            ModuleDefinition module => module.Assembly.Name.Name,
            AssemblyNameReference reference => reference.Name,
            _ => null,
        };
        var reflected = assemblyName is null
            ? null
            : Type.GetType($"{type.GetElementType().FullName.Replace('/', '+')}, {assemblyName}");
        return reflected is not null && typeof(IRunsAgainWhenRaced).IsAssignableFrom(reflected) ? reflected : null;
    }

    private HashSet<string> PermissionChecks()
    {
        var checks = new HashSet<string>(StringComparer.Ordinal);
        var methods = AllTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && !m.IsConstructor).ToList();
        for (var added = true; added;)
        {
            added = false;
            foreach (var method in methods.Where(m => !checks.Contains(m.FullName)))
                if (BodyOf(method).Any(i => CallsAny(i, checks)))
                    added |= checks.Add(method.FullName);
        }
        return checks;
    }

    private static bool CallsAny(Instruction instruction, HashSet<string> checks)
        => instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference method }
           && (method.Name.StartsWith("Require", StringComparison.Ordinal)
                   && PermissionCheckTypes.Contains(method.DeclaringType.GetElementType().FullName)
               || checks.Contains(method.GetElementMethod().FullName));

    private static bool ReadsADbSet(Instruction instruction)
        => instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference method }
           && IsContext(method.DeclaringType)
           && (method.Name == "Set" || method.Name.StartsWith("get_", StringComparison.Ordinal)
               && method.ReturnType is GenericInstanceType { ElementType.FullName: "Microsoft.EntityFrameworkCore.DbSet`1" });

    private static bool IsContext(TypeReference type)
    {
        for (var current = type.Resolve(); current is not null; current = current.BaseType?.Resolve())
            if (current.FullName == "Microsoft.EntityFrameworkCore.DbContext")
                return true;
        return false;
    }

    private static bool IsRequestHandler(TypeDefinition type)
        => type is { IsClass: true, IsAbstract: false }
           && type.Interfaces.Any(i => i.InterfaceType.GetElementType().FullName.StartsWith("MediatR.IRequestHandler`", StringComparison.Ordinal));

    private static Mono.Collections.Generic.Collection<Instruction> BodyOf(MethodDefinition method)
    {
        var body = BodyMethodOf(method);
        return body.HasBody ? body.Body.Instructions : [];
    }

    private static TypeReference? CreatedType(Instruction instruction) => instruction switch
    {
        { OpCode.Code: Code.Newobj, Operand: MethodReference constructor } => constructor.DeclaringType,
        { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference { Name: "<Clone>$" } clone } => clone.DeclaringType,
        { OpCode.Code: Code.Initobj, Operand: TypeReference type } => type,
        _ => null,
    };

    private IEnumerable<TypeDefinition> RequestHandlers() => AllTypes().Where(IsRequestHandler);

    private static IEnumerable<TypeReference> HandledRequests(TypeDefinition handler)
        => handler.Interfaces
            .Select(i => i.InterfaceType)
            .OfType<GenericInstanceType>()
            .Where(i => i.ElementType.FullName.StartsWith("MediatR.IRequestHandler`", StringComparison.Ordinal))
            .Select(i => i.GenericArguments[0]);

    private static bool SavesMoreThanOnceInARun(TypeDefinition handler)
    {
        var methods = MethodsOf(handler).ToList();
        var commits = SavingMethods(methods, escapingOnly: false);
        var runsAgain = SavingMethods(methods, escapingOnly: true);
        return methods.Any(method =>
        {
            var later = SaveSites(method, runsAgain, escapingOnly: true).ToHashSet();
            return later.Count > 0
                   && SaveSites(method, commits, escapingOnly: false).Any(site => Reachable(site).Any(later.Contains));
        });
    }

    private static HashSet<MethodDefinition> SavingMethods(List<MethodDefinition> methods, bool escapingOnly)
    {
        var saving = new HashSet<MethodDefinition>();
        for (var added = true; added;)
        {
            added = false;
            foreach (var method in methods.Where(m => !saving.Contains(m)))
                if (SaveSites(method, saving, escapingOnly).Any())
                    added |= saving.Add(method);
        }
        return saving;
    }

    // A save whose exception a catch of each exception takes cannot run the command again, but its commit still counts
    private static IEnumerable<Instruction> SaveSites(MethodDefinition method, HashSet<MethodDefinition> saving, bool escapingOnly)
    {
        var body = BodyMethodOf(method);
        return BodyOf(method).Where(i =>
            IsSave(i) && !(escapingOnly && IsInATryThatTakesEachException(body, i))
            || i is { OpCode.Code: Code.Call or Code.Callvirt or Code.Ldftn or Code.Ldvirtftn, Operand: MethodReference called }
               && called.Resolve() is { } target && target != method && saving.Contains(target));
    }

    // A catch that takes each exception and throws none again. A catch of the compiler that keeps the exception for
    // an await in the catch throws it again through ExceptionDispatchInfo, so such a method gets no exemption
    private static bool IsInATryThatTakesEachException(MethodDefinition body, Instruction instruction)
        => body.HasBody
           && !body.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "ExceptionDispatchInfo" })
           && body.Body.ExceptionHandlers.Any(handler =>
               handler.TryStart.Offset <= instruction.Offset && instruction.Offset < handler.TryEnd.Offset
               && !IsAsyncMachineCatch(handler)
               && (handler.HandlerType == ExceptionHandlerType.Filter && FiltersOnlyCancellation(handler)
                   || handler.HandlerType == ExceptionHandlerType.Catch
                      && handler.CatchType.FullName is "System.Exception" or "System.Object")
               && !Between(handler.HandlerStart, handler.HandlerEnd).Any(i => i.OpCode.Code is Code.Throw or Code.Rethrow));

    private static bool FiltersOnlyCancellation(ExceptionHandler handler)
    {
        var filter = Between(handler.FilterStart, handler.HandlerStart).ToList();
        return filter is [{ OpCode.Code: Code.Isinst, Operand: TypeReference { FullName: "System.Exception" } }, ..]
               && filter.All(i => i.OpCode.Code is not (Code.Call or Code.Callvirt or Code.Newobj))
               && filter.All(i => i.OpCode.Code != Code.Isinst
                   || i.Operand is TypeReference { FullName: "System.Exception" or "System.OperationCanceledException" });
    }

    private static IEnumerable<Instruction> Between(Instruction start, Instruction? end)
    {
        for (var instruction = start; instruction is not null && instruction != end; instruction = instruction.Next)
            yield return instruction;
    }

    private static MethodDefinition BodyMethodOf(MethodDefinition method)
        => (method.CustomAttributes
                .FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.AsyncStateMachineAttribute")
                ?.ConstructorArguments[0].Value as TypeReference)
            ?.Resolve()?.Methods.FirstOrDefault(m => m.Name == "MoveNext") ?? method;

    private static int CallSites(TypeDefinition type, Func<Instruction, bool> matches)
        => type.Methods.Where(m => m.HasBody).Sum(m => m.Body.Instructions.Count(matches))
           + type.NestedTypes.Sum(nested => CallSites(nested, matches));

    private static bool IsSave(Instruction instruction)
        => instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference { Name: "SaveChanges" or "SaveChangesAsync" or "SaveAndEnqueueAsync" } method }
           && IsContext(method.DeclaringType);

    private static bool TakesARootLock(Instruction instruction)
        => instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference method }
           && method.Name.StartsWith("Run", StringComparison.Ordinal)
           && method.DeclaringType.FullName == "Recall.Server.Databases.RootLock";

    private static IEnumerable<MethodDefinition> MethodsOf(TypeDefinition type)
        => type.Methods.Where(m => m.HasBody).Concat(type.NestedTypes.SelectMany(MethodsOf));

    private static IEnumerable<MethodReference> EffectsBeforeASave(Mono.Collections.Generic.Collection<Instruction> body)
    {
        var saves = body.Where(IsSave).ToHashSet();
        if (saves.Count == 0)
            return [];
        return body
            .Where(i => i.Operand is MethodReference method && IsEffect(method))
            .Where(effect => Reachable(effect).Any(saves.Contains))
            .Select(effect => (MethodReference)effect.Operand);
    }

    private static IEnumerable<Instruction> Reachable(Instruction start)
    {
        var seen = new HashSet<Instruction>();
        var next = new Stack<Instruction>(Successors(start));
        while (next.TryPop(out var instruction))
        {
            if (!seen.Add(instruction))
                continue;
            yield return instruction;
            foreach (var successor in Successors(instruction))
                next.Push(successor);
        }
    }

    private static IEnumerable<Instruction> Successors(Instruction instruction)
    {
        IEnumerable<Instruction> targets = instruction.Operand switch
        {
            Instruction target => [target],
            Instruction[] cases => cases,
            _ => [],
        };
        return instruction.OpCode.FlowControl switch
        {
            FlowControl.Branch => targets,
            FlowControl.Cond_Branch => instruction.Next is null ? targets : targets.Append(instruction.Next),
            FlowControl.Return or FlowControl.Throw => [],
            _ => instruction.Next is null ? [] : [instruction.Next],
        };
    }

    private static bool IsEffect(MethodReference method)
    {
        var type = method.DeclaringType.GetElementType().FullName;
        return type == "Serilog.ILogger"
               || type.StartsWith("System.Diagnostics.Metrics.", StringComparison.Ordinal) && method.Name is "Add" or "Record"
               || method.DeclaringType.Name.EndsWith("Metrics", StringComparison.Ordinal) && method.DeclaringType.Namespace.StartsWith("Recall.", StringComparison.Ordinal)
               || type.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal)
               || method.Name.StartsWith("Enqueue", StringComparison.Ordinal);
    }

    private static bool IsInterceptor(TypeDefinition type)
    {
        for (var current = type; current is not null; current = current.BaseType?.Resolve())
            if (current.FullName == "Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor"
                || current.Interfaces.Any(i => i.InterfaceType.FullName == "Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor"))
                return true;
        return false;
    }

    private static bool IsSaveHookName(string name) => name.StartsWith("SavingChanges", StringComparison.Ordinal)
                                                       || name.StartsWith("SavedChanges", StringComparison.Ordinal);

    private static IEnumerable<MethodDefinition> SubscribedSaveHooks(MethodDefinition method)
    {
        MethodDefinition? pending = null;
        foreach (var instruction in BodyOf(method))
        {
            if (instruction is { OpCode.Code: Code.Ldftn or Code.Ldvirtftn, Operand: MethodReference target })
                pending = target.Resolve();
            else if (instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference { Name: "add_SavingChanges" or "add_SavedChanges" } }
                     && pending is not null)
                yield return pending;
        }
    }

    private static IEnumerable<MethodDefinition> ReachableInType(MethodDefinition start)
    {
        var outer = Outermost(start.DeclaringType);
        var seen = new HashSet<MethodDefinition>();
        var next = new Stack<MethodDefinition>([start]);
        while (next.TryPop(out var method))
        {
            if (!seen.Add(method))
                continue;
            yield return method;
            foreach (var called in BodyOf(method)
                         .Select(i => (i.Operand as MethodReference)?.Resolve())
                         .OfType<MethodDefinition>()
                         .Where(m => m.HasBody && Outermost(m.DeclaringType) == outer))
                next.Push(called);
        }
    }

    private static bool IsWrite(Instruction instruction)
        => IsSave(instruction)
           || instruction is { OpCode.Code: Code.Call or Code.Callvirt, Operand: MethodReference method }
           && (method.Name.StartsWith("ExecuteUpdate", StringComparison.Ordinal) || method.Name.StartsWith("ExecuteDelete", StringComparison.Ordinal))
           && method.DeclaringType.Namespace == "Microsoft.EntityFrameworkCore";

    private bool IsSharedPlumbing(TypeDefinition outer)
        => outer.Namespace == _sharedPlumbing || outer.Namespace.StartsWith(_sharedPlumbing + ".", StringComparison.Ordinal);

    private IEnumerable<TypeDefinition> CoreTypes()
    {
        var adapterNames = AdapterNames();
        return AllTypes().Where(type =>
        {
            var outer = Outermost(type);
            return (outer.Namespace == _rootNamespace || outer.Namespace.StartsWith(_rootNamespace + ".", StringComparison.Ordinal))
                && !IsSharedPlumbing(outer)
                && !adapterNames.Contains(outer.FullName)
                && !_compositionRoot.Contains(outer.FullName);
        });
    }

    /// <summary>
    /// The top-level types that use a type whose full name starts with one of the prefixes, for example a namespace,
    /// and that is not in the allowed set.
    /// </summary>
    private static string[] TypesWithDependencyOnAny(
        IEnumerable<TypeDefinition> types, string[] prefixes, HashSet<string> allowed)
        => types
            .Where(type => ReferencedTypes(type).Any(name => !allowed.Contains(name) && prefixes.Any(prefix =>
                name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal)
                || name.StartsWith(prefix + "/", StringComparison.Ordinal)
                || name.StartsWith(prefix + "`", StringComparison.Ordinal))))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// The full names of the types in the signatures, the attributes, the generic constraints, and the method bodies
    /// of a type. A generic argument names its own type, so <c>List`1&lt;IResult&gt;</c> also gives <c>IResult</c>.
    /// </summary>
    private static IEnumerable<string> ReferencedTypes(TypeDefinition type)
    {
        var found = new List<TypeReference?> { type.BaseType };
        found.AddRange(type.Interfaces.Select(i => i.InterfaceType));
        found.AddRange(AttributeTypes(type));
        found.AddRange(ConstraintTypes(type));
        foreach (var field in type.Fields)
        {
            found.Add(field.FieldType);
            found.AddRange(AttributeTypes(field));
        }
        foreach (var property in type.Properties)
        {
            found.Add(property.PropertyType);
            found.AddRange(AttributeTypes(property));
        }
        foreach (var @event in type.Events)
        {
            found.Add(@event.EventType);
            found.AddRange(AttributeTypes(@event));
        }
        foreach (var method in type.Methods)
        {
            found.Add(method.ReturnType);
            found.AddRange(AttributeTypes(method));
            found.AddRange(AttributeTypes(method.MethodReturnType));
            found.AddRange(ConstraintTypes(method));
            foreach (var parameter in method.Parameters)
            {
                found.Add(parameter.ParameterType);
                found.AddRange(AttributeTypes(parameter));
            }
            if (!method.HasBody)
                continue;
            found.AddRange(method.Body.Variables.Select(v => v.VariableType));
            foreach (var instruction in method.Body.Instructions)
                found.AddRange(OperandTypes(instruction));
        }
        return found.OfType<TypeReference>().SelectMany(Flatten).Select(t => t.FullName).Distinct();
    }

    private static IEnumerable<TypeReference> ConstraintTypes(IGenericParameterProvider provider)
        => provider.GenericParameters.SelectMany(parameter => parameter.Constraints
            .Select(c => c.ConstraintType)
            .Concat(AttributeTypes(parameter)));

    /// <summary>The type of each attribute, and each type in its constructor arguments and its named arguments.</summary>
    private static IEnumerable<TypeReference> AttributeTypes(Mono.Cecil.ICustomAttributeProvider provider)
        => provider.CustomAttributes.SelectMany(attribute => attribute.ConstructorArguments
            .Concat(attribute.Properties.Select(p => p.Argument))
            .Concat(attribute.Fields.Select(f => f.Argument))
            .SelectMany(ArgumentTypes)
            .Prepend(attribute.AttributeType));

    // A typeof argument is a TypeReference. A params or array argument holds more arguments
    private static IEnumerable<TypeReference> ArgumentTypes(CustomAttributeArgument argument) => argument.Value switch
    {
        TypeReference type => [type, argument.Type],
        CustomAttributeArgument inner => ArgumentTypes(inner).Append(argument.Type),
        CustomAttributeArgument[] items => items.SelectMany(ArgumentTypes).Append(argument.Type),
        _ => [argument.Type],
    };

    private static IEnumerable<TypeReference?> OperandTypes(Instruction instruction) => instruction.Operand switch
    {
        TypeReference typeReference => [typeReference],
        MethodReference method => method.Parameters.Select(p => p.ParameterType)
            .Append(method.DeclaringType)
            .Append(method.ReturnType)
            .Concat(method is GenericInstanceMethod generic ? generic.GenericArguments : []),
        FieldReference field => [field.DeclaringType, field.FieldType],
        _ => [],
    };

    // A generic instance, an array, or a by-ref type also uses its element type and its generic arguments
    private static IEnumerable<TypeReference> Flatten(TypeReference type)
    {
        yield return type;
        if (type is TypeSpecification specification)
            foreach (var inner in Flatten(specification.ElementType))
                yield return inner;
        if (type is GenericInstanceType generic)
            foreach (var inner in generic.GenericArguments.SelectMany(Flatten))
                yield return inner;
    }

    /// <summary>Each type of the assembly, also each nested type and each type that the compiler generates.</summary>
    private IEnumerable<TypeDefinition> AllTypes() => _module.GetTypes();

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
