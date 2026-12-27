namespace Recall.UnitTests.Architecture;

using Recall.ArchitectureFixtures;
using Shouldly;

/// <summary>
/// The Server is one project, and an adapter lives in the folder of its feature, next to the core. So no project
/// reference and no folder keeps the transports out of the core. <see cref="BoundaryScanner"/> enforces these rules
/// by type instead. The rules run on the Server, which must pass, and on <c>Recall.ArchitectureFixtures</c>,
/// which has one violation for each rule and each place that the scan reads, so a broken scan cannot pass with no
/// results.
/// </summary>
public class EntrypointBoundaryTests
{
    /// <summary>
    /// The host wiring of the Server, outside <c>Program</c>. <c>HostExtensions</c> adds OpenTelemetry, Serilog, and
    /// the health checks of the host, and it maps the health endpoints. So it uses <c>HttpContext</c>,
    /// <c>PathString</c>, and the routing types, the same as <c>Program</c>.
    /// </summary>
    private static readonly string[] ServerCompositionRoot =
    [
        "Recall.Server.Resources.Extensions.HostExtensions",
    ];

    /// <summary>
    /// The transport types that the core of the Server can use. <c>ConfigureServices</c> gets a
    /// <c>WebApplicationBuilder</c>, but that type is in <c>Microsoft.AspNetCore.Builder</c>, so it needs no entry.
    /// </summary>
    private static readonly string[] ServerAllowedTransportTypes = [];

    private static readonly string[] JobsWithAScopeForEachCommand =
    [
        "Recall.Server.Domain.Recordings.Jobs.TranscribeRecordingJob",
    ];

    private static readonly Lazy<BoundaryScanner> Server = new(() => new BoundaryScanner(
        typeof(Recall.Server.Resources.PagedList).Assembly,
        "Recall.Server",
        ServerCompositionRoot,
        ServerAllowedTransportTypes));

    private static readonly Lazy<BoundaryScanner> Fixtures = new(() => new BoundaryScanner(
        typeof(FixtureMarker).Assembly,
        FixtureMarker.RootNamespace,
        allowedTransportTypes: [FixtureMarker.AllowedTransportType]));

    [Test]
    public void core_does_not_use_a_transport_library()
    {
        // Act & Assert
        Server.Value.CoreThatUsesATransport().ShouldBeEmpty(
            "Move the transport code to an adapter in the feature folder, or map the transport type to a core type in the adapter.");
    }

    [Test]
    public void core_does_not_use_an_adapter_or_the_shared_plumbing()
    {
        // Act & Assert
        Server.Value.CoreThatUsesAnEntrypoint().ShouldBeEmpty(
            "A feature, a service, or the database must not depend on an entrypoint. Move the shared code to the core.");
    }

    [Test]
    public void adapters_do_not_use_the_database()
    {
        // Act & Assert
        Server.Value.AdaptersThatUseTheDatabase().ShouldBeEmpty(
            "An adapter sends a MediatR request. The handler reads and writes the database.");
    }

    [Test]
    public void only_an_entrypoint_creates_a_command_that_runs_again_when_raced()
    {
        // Act & Assert
        Server.Value.CoreThatCreatesARunAgainRequest().Except(JobsWithAScopeForEachCommand).ShouldBeEmpty(
            "A run again discards each tracked change of the scope, also those of the handler that sent the command. " +
            "Send the command from an entrypoint, or call the domain method of the command in the handler.");
    }

    [Test]
    public void endpoints_are_colocated_named_and_typed()
    {
        // Act & Assert
        Server.Value.EndpointFaults().ShouldBeEmpty(
            "Each line names the fix. An endpoint is a public sealed [Feature]Endpoint in " +
            "Domain/[Entity]s/Features/[Feature]/[Feature].Http.cs, next to [Feature].cs. See docs/backend/endpoints.md.");
    }

    [Test]
    public void mcp_tools_are_colocated_named_and_described()
    {
        // Act & Assert
        Server.Value.ToolFaults().ShouldBeEmpty(
            "Each line names the fix. A tool type is a public static [Feature]Tool in " +
            "Domain/[Entity]s/Features/[Feature]/[Feature].Mcp.cs, next to [Feature].cs. See docs/backend/endpoints.md.");
    }

    [Test]
    public void no_route_id_has_a_constraint()
    {
        // Act & Assert
        Server.Value.RouteIdsWithAConstraint().ShouldBeEmpty(
            "Remove the constraint from the ID in the route, such as {id:int}. The handler gives the 404 with its " +
            "problem details, and a validator checks the shape.");
    }

    [Test]
    public void handlers_check_the_permission_before_the_first_query()
    {
        // Act & Assert
        Server.Value.HandlersThatQueryBeforeTheCheck().ShouldBeEmpty(
            "A caller without the permission must get a 403 for any ID, not a 404 that tells it the row does not exist. " +
            "Move the Require call of Caller, IPermissionGuard, or RequireJournalOwner above the first read of a DbSet in Handle.");
    }

    [Test]
    public void adapters_do_not_check_a_permission()
    {
        // Act & Assert
        Server.Value.AdaptersThatCheckAPermission().ShouldBeEmpty(
            "An adapter sends a MediatR request and checks nothing, so each entrypoint gets the same check. Remove the " +
            "Caller or IPermissionGuard use from the adapter, and require the permission in the handler.");
    }

    [Test]
    public void adapters_do_not_catch_an_exception()
    {
        // Act & Assert
        Server.Value.AdaptersThatCatch().ShouldBeEmpty(
            "An adapter lets each exception go, so each entrypoint gives the same response. Remove the try and catch " +
            "from the adapter. The exception handler of the transport maps each domain exception to its response.");
    }

    [Test]
    public void a_command_that_runs_again_saves_once()
    {
        // Act & Assert
        Server.Value.RunAgainHandlersThatSaveMoreThanOnce().ShouldBeEmpty(
            "Make each change of the command, then call SaveChangesAsync one time at the end of the handler. A run again " +
            "discards the tracked changes, so a first save that committed runs again.");
    }

    [Test]
    public void a_handler_takes_at_most_one_root_lock()
    {
        // Act & Assert
        Server.Value.HandlersThatTakeMoreThanOneLock().ShouldBeEmpty(
            "Do all the work that needs the lock in one RootLock.Tenant.RunSharedAsync or RunExclusiveAsync call.");
    }

    [Test]
    public void only_an_entrypoint_creates_a_command_whose_handler_takes_a_lock()
    {
        // Act & Assert
        Server.Value.CoreThatCreatesALockingRequest().ShouldBeEmpty(
            "MediatR runs the handler in the scope of the sender, so a sender that holds a lock or a transaction waits " +
            "on itself. Send the command from an entrypoint, or call the domain method in the handler.");
    }

    [Test]
    public void a_command_that_runs_again_has_no_effect_before_the_save()
    {
        // Act & Assert
        Server.Value.RunAgainHandlersWithAnEffectBeforeTheSave().ShouldBeEmpty(
            "Move the log, the metric, the HTTP call, or the enqueue after the save, or enqueue in the callback of " +
            "SaveAndEnqueueAsync. A lost race runs the handler again from the start, so an effect before the save runs " +
            "one time for each run.");
    }

    [Test]
    public void a_save_hook_does_not_write()
    {
        // Act & Assert
        Server.Value.SaveHooksThatWrite().ShouldBeEmpty(
            "Do not save, ExecuteUpdate, or ExecuteDelete in a SavingChanges or SavedChanges hook. The hook runs in the " +
            "turn of the save in the writer line, so the second write waits on the first. Track the change in the same " +
            "save, or write after the save returns.");
    }

    [Test]
    public void each_kind_of_server_type_is_found()
    {
        // Act
        var adapters = Server.Value.AdapterNames();

        // Assert
        adapters.ShouldContain("Recall.Server.Domain.Tenants.Features.AddTenantEndpoint");
        adapters.ShouldContain("Recall.Server.Domain.Tenants.Features.AddTenantTool");

        var core = Server.Value.CoreNames();
        core.ShouldContain("Recall.Server.Databases.AppDbContext");
        core.ShouldContain("Recall.Server.Domain.Tenants.Features.AddTenant");
        core.ShouldContain("Recall.Server.Domain.Users.CurrentUserService");
    }

    [Test]
    public void rule_1_finds_each_kind_of_transport_use()
    {
        // Act & Assert
        Fixtures.Value.CoreThatUsesATransport().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.CoreWithAsyncTransportUse",
            "Recall.ArchitectureFixtures.Core.CoreWithGenericConstraint`1",
            "Recall.ArchitectureFixtures.Core.CoreWithHttpResult",
            "Recall.ArchitectureFixtures.Core.CoreWithMethodGenericConstraint",
            "Recall.ArchitectureFixtures.Core.CoreWithNamedAttributeArgument",
            "Recall.ArchitectureFixtures.Core.CoreWithReturnAttribute",
        ]);
    }

    [Test]
    public void rule_2_finds_core_that_uses_an_entrypoint()
    {
        // Act & Assert
        Fixtures.Value.CoreThatUsesAnEntrypoint().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.CoreWithAdapter",
            "Recall.ArchitectureFixtures.Core.CoreWithSharedPlumbing",
        ]);
    }

    [Test]
    public void rule_3_finds_adapters_that_use_the_database()
    {
        // Act & Assert
        Fixtures.Value.AdaptersThatUseTheDatabase().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Adapters.EndpointWithDatabase",
            "Recall.ArchitectureFixtures.Adapters.ToolWithDatabase",
            "Recall.ArchitectureFixtures.Resources.Entrypoints.PlumbingWithDatabase",
        ]);
    }

    [Test]
    public void rule_4_finds_core_that_creates_a_command_that_runs_again()
    {
        // Act & Assert
        Fixtures.Value.CoreThatCreatesARunAgainRequest().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.CoreWithAsyncRunAgainCommand",
            "Recall.ArchitectureFixtures.Core.CoreWithRunAgainCommand",
            "Recall.ArchitectureFixtures.Core.CoreWithRunAgainCopy",
            "Recall.ArchitectureFixtures.Core.CoreWithRunAgainStructInPlace",
            "Recall.ArchitectureFixtures.Core.CoreWithRunAgainStructOfDefault",
            "Recall.ArchitectureFixtures.Core.RunAgainCommandWithFactory",
        ]);
    }

    private static bool InTheThingsFixtures(string problem)
        => problem.StartsWith("Recall.ArchitectureFixtures.Domain.Things.", StringComparison.Ordinal);

    [Test]
    public void rule_5_finds_an_endpoint_out_of_place_or_out_of_shape()
    {
        // Act & Assert
        Fixtures.Value.EndpointFaults().Where(InTheThingsFixtures).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Domain.Things.Features.LooseThingEndpoint: make Accept return a Task of a typed result, such as Task<Ok<TDto>> or Task<Results<Ok<TDto>, NotFound>>",
            "Recall.ArchitectureFixtures.Domain.Things.Features.LooseThingEndpoint: make Handle return a Task of a typed result, such as Task<Ok<TDto>> or Task<Results<Ok<TDto>, NotFound>>",
            "Recall.ArchitectureFixtures.Domain.Things.Features.LooseThingEndpoint: make the endpoint sealed",
            "Recall.ArchitectureFixtures.Domain.Things.Features.LooseThingEndpoint: move the adapter to Features/LooseThing/LooseThing.Http.cs",
            "Recall.ArchitectureFixtures.Domain.Things.Features.LooseThingEndpoint: put the static class LooseThing with its request and handler in Features/LooseThing/LooseThing.cs, in the namespace Recall.ArchitectureFixtures.Domain.Things.Features",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ThingRoutes: make Count return a Task of a typed result, such as Task<Ok<TDto>> or Task<Results<Ok<TDto>, NotFound>>",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ThingRoutes: make the lambda of Map return a Task of a typed result, such as Task<Ok<TDto>> or Task<Results<Ok<TDto>, NotFound>>",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ThingRoutes: name the adapter [Feature]Endpoint",
        ]);
    }

    [Test]
    public void rule_6_finds_a_tool_out_of_place_or_out_of_shape()
    {
        // Act & Assert
        Fixtures.Value.ToolFaults().Where(InTheThingsFixtures).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool.Handle: add [Description] to the parameter filter",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool.Handle: add [Description] to the parameter ids",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool.Handle: add [Description] to the tool",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool.Handle: return one object, such as McpPage<TDto>, not a list",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool.Handle: set UseStructuredContent = true on [McpServerTool]",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool: move the adapter to Features/ShapelessThing/ShapelessThing.Mcp.cs",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ShapelessThingTool: put the static class ShapelessThing with its request and handler in Features/ShapelessThing/ShapelessThing.cs, in the namespace Recall.ArchitectureFixtures.Domain.Things.Features",
            "Recall.ArchitectureFixtures.Domain.Things.Features.ThingTools: name the adapter [Feature]Tool",
        ]);
    }

    [Test]
    public void rule_7_finds_a_route_id_with_a_constraint()
    {
        // Act & Assert
        Fixtures.Value.RouteIdsWithAConstraint().ShouldBe(["/things/{id:int}/loose", "/things/{id:long}/notes", "/things/{id}/parts/{partId:guid}"]);
    }

    [Test]
    public void rule_8_finds_a_handler_that_queries_before_the_check()
    {
        // Act & Assert
        Fixtures.Value.HandlersThatQueryBeforeTheCheck().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.Handlers.LoadBeforeTheCheck",
            "Recall.ArchitectureFixtures.Core.Handlers.LoadBeforeTheJournalCheck",
            "Recall.ArchitectureFixtures.Core.Handlers.SetBeforeAGuardMethod",
        ]);
    }

    [Test]
    public void rule_9_finds_an_adapter_that_checks_a_permission()
    {
        // Act & Assert
        Fixtures.Value.AdaptersThatCheckAPermission().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Adapters.Rules.EndpointWithPermissionCheck",
            "Recall.ArchitectureFixtures.Adapters.Rules.ToolWithCaller",
        ]);
    }

    [Test]
    public void rule_10_finds_an_adapter_that_catches_or_filters_an_exception()
    {
        // Act & Assert
        Fixtures.Value.AdaptersThatCatch().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Adapters.Rules.EndpointWithBareCatch",
            "Recall.ArchitectureFixtures.Adapters.Rules.EndpointWithCatch",
            "Recall.ArchitectureFixtures.Adapters.Rules.ToolWithFilter",
        ]);
    }

    [Test]
    public void rule_11_finds_a_command_that_runs_again_and_saves_twice()
    {
        // Act & Assert
        Fixtures.Value.RunAgainHandlersThatSaveMoreThanOnce().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.Handlers.FirstSaveTakesEachException/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SaveInALoop/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SaveThenAHelperThatSaves/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SaveTwice/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SecondSaveInACatchThatThrowsAgain/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SecondSaveInAConditionOnEachException/Handler",
            "Recall.ArchitectureFixtures.Core.Handlers.SecondSaveInANarrowFilter/Handler",
        ]);
    }

    [Test]
    public void rule_12_finds_a_handler_with_two_locks()
    {
        // Act & Assert
        Fixtures.Value.HandlersThatTakeMoreThanOneLock()
            .ShouldBe(["Recall.ArchitectureFixtures.Core.Handlers.TwoLocks/Handler"]);
    }

    [Test]
    public void rule_13_finds_core_that_creates_a_locking_command()
    {
        // Act & Assert
        Fixtures.Value.CoreThatCreatesALockingRequest()
            .ShouldBe(["Recall.ArchitectureFixtures.Core.Handlers.CoreWithLockingCommand"]);
    }

    [Test]
    public void rule_14_finds_an_effect_before_the_save_of_a_command_that_runs_again()
    {
        // Act & Assert
        Fixtures.Value.RunAgainHandlersWithAnEffectBeforeTheSave()
            .ShouldBe(["Recall.ArchitectureFixtures.Core.Handlers.LogBeforeTheSave/Handler: ILogger.Information"]);
    }

    [Test]
    public void rule_15_finds_a_save_hook_that_writes()
    {
        // Act & Assert
        Fixtures.Value.SaveHooksThatWrite().ShouldBe(
        [
            "Recall.ArchitectureFixtures.Core.Handlers.SaveInSavedChanges.OnSaved",
            "Recall.ArchitectureFixtures.Core.Handlers.WriteInSavingChanges.SavingChangesAsync",
        ]);
    }

    [Test]
    public void the_fixtures_sort_each_kind_of_type()
    {
        // Act
        var adapters = Fixtures.Value.AdapterNames();

        // Assert
        adapters.ShouldContain("Recall.ArchitectureFixtures.Adapters.CleanEndpoint");

        // A clean core type, and a core type that uses only the allowed transport type, are not in rule 1
        var core = Fixtures.Value.CoreNames();
        core.ShouldContain("Recall.ArchitectureFixtures.Core.CleanCore");
        core.ShouldContain("Recall.ArchitectureFixtures.Core.CoreWithAllowedTransportType");
    }
}
