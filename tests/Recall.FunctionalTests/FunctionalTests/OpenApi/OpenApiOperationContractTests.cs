namespace Recall.FunctionalTests.FunctionalTests.OpenApi;

using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Recall.FunctionalTests.FunctionalTests.Access;
using Recall.Server.Databases;
using Recall.Server.Domain;
using Shouldly;
using static OpenApiDocumentTests;

// Each test checks that the document declares a status or a shape that a handler can give
public class OpenApiOperationContractTests
{
    private static readonly string[] ChangesOfARecord = ["put", "patch", "delete"];

    [Test]
    public async Task each_operation_has_a_tag_and_a_summary()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var gaps = Operations(root)
            .Where(o => o.Operation["tags"] is not JsonArray { Count: > 0 } || string.IsNullOrWhiteSpace(Text(o.Operation["summary"])))
            .Select(o => $"{o.Name}: it has no tag or no summary. Give the endpoint .WithTags with the name of its entity, "
                + "and give its public static Handle method an XML <summary>.")
            .ToList();

        // Assert
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_success_body_has_a_schema()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var gaps = Operations(root)
            .SelectMany(o => o.Operation["responses"]!.AsObject()
                .Where(r => r.Key[0] == '2' && r.Value?["content"] is JsonObject)
                .SelectMany(r => r.Value!["content"]!.AsObject()
                    .Where(c => c.Value?["schema"] is null)
                    .Select(c => $"{o.Name} {r.Key} {c.Key}: the body has no schema. Return a TypedResults result with a "
                        + "typed DTO, for example Task<Ok<UserDto>>.")))
            .ToList();

        // Assert
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_operation_with_a_query_parameter_or_a_body_declares_a_bad_request()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var gaps = Operations(root)
            .Where(o => o.Operation["requestBody"] is not null
                || (o.Operation["parameters"] as JsonArray ?? []).Any(p => Text(p?["in"]) == "query"))
            .Where(o => o.Operation["responses"]?["400"] is null)
            .Select(o => $"{o.Name}: a query value or a body that does not bind gives 400. Add .ProducesValidationProblem() "
                + "to the endpoint.")
            .ToList();

        // Assert
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_change_of_a_record_declares_a_conflict()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var gaps = Operations(root)
            .Where(o => ChangesOfARecord.Contains(o.Method) && o.Name.Contains('{', StringComparison.Ordinal))
            .Where(o => o.Operation["responses"]?["409"] is null)
            .Select(o => $"{o.Name}: a change of an existing record can lose a race with another save, which gives 409. Add "
                + ".ProducesValidationProblem(StatusCodes.Status409Conflict) to the endpoint.")
            .ToList();

        // Assert
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_operation_that_sends_a_command_that_runs_again_when_raced_declares_a_conflict()
    {
        // Arrange
        var root = await LoadDocumentAsync();
        var reach = Reach();
        var methods = EndpointMethods();

        // Act
        var raced = Operations(root)
            .Where(o => methods.TryGetValue(Text(o.Operation["operationId"]) ?? "", out var method) && reach.SendsRacedCommand(method))
            .ToList();
        var gaps = raced
            .Where(o => o.Operation["responses"]?["409"] is null)
            .Select(o => $"{o.Name}: it sends an IRunsAgainWhenRaced command, and RaceRetryBehavior gives 409 when the "
                + "command loses each race. Add .ProducesValidationProblem(StatusCodes.Status409Conflict) to the endpoint.")
            .ToList();

        // Assert
        raced.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_operation_whose_handler_can_refuse_the_caller_declares_forbidden()
    {
        // Arrange
        var root = await LoadDocumentAsync();
        var reach = Reach();
        var methods = EndpointMethods();

        // Act
        var gaps = Operations(root)
            .Where(o => o.Operation["responses"]?["403"] is null)
            .Select(o => (o.Name, Id: Text(o.Operation["operationId"]) ?? ""))
            .Where(o => !EndpointAccessSweepTests.OpenToEachMember.ContainsKey(o.Id)
                || (methods.TryGetValue(o.Id, out var method) && reach.CanThrowForbidden(method)))
            .Select(o => $"{o.Name}: its handler checks a permission or the journal of the caller (a Require* method "
                + "that throws ForbiddenAccessException), so it gives 403. Add .ProducesProblem(StatusCodes.Status403Forbidden) "
                + "to the endpoint. If each member can call it and the handler throws no ForbiddenAccessException, add its "
                + $"name to {nameof(EndpointAccessSweepTests)}.{nameof(EndpointAccessSweepTests.OpenToEachMember)} with the reason.")
            .ToList();

        // Assert
        methods.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task no_operation_has_a_search_parameter()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var gaps = Operations(root)
            .Where(o => (o.Operation["parameters"] as JsonArray ?? [])
                .Any(p => string.Equals(Text(p?["name"]), "search", StringComparison.OrdinalIgnoreCase)))
            .Select(o => $"{o.Name}: it has a search parameter. Remove it. The SPA sends the text of a search box as a "
                + "QueryKit filter in the filters parameter.")
            .ToList();

        // Assert
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task no_schema_is_both_a_request_body_and_a_response()
    {
        // Arrange
        var root = await LoadDocumentAsync();
        var operations = Operations(root).ToList();

        // Act
        var requests = operations
            .SelectMany(o => (o.Operation["requestBody"]?["content"] as JsonObject ?? []).Select(c => SchemaName(c.Value?["schema"])))
            .OfType<string>()
            .ToHashSet();
        var shared = operations
            .SelectMany(o => o.Operation["responses"]!.AsObject()
                .SelectMany(r => (r.Value?["content"] as JsonObject ?? []).Select(c => SchemaName(c.Value?["schema"]))))
            .OfType<string>()
            .Where(requests.Contains)
            .Distinct()
            .Select(name => $"{name}: it is a request body and a response. Give the request its own DTO, such as "
                + "<Entity>ForCreationDto or <Entity>ForUpdateDto.")
            .ToList();

        // Assert
        shared.ShouldBeEmpty();
    }

    [Test]
    public async Task no_schema_has_the_name_of_an_entity()
    {
        // Arrange
        var root = await LoadDocumentAsync();
        // Reflection, a test: it reads the name of each entity of the Server
        var entities = typeof(BaseEntity).Assembly.GetTypes()
            .Where(type => type.IsClass && type.IsSubclassOf(typeof(BaseEntity)))
            .Select(type => type.Name)
            .ToHashSet();

        // Act
        var gaps = root["components"]!["schemas"]!.AsObject()
            .Select(schema => schema.Key)
            .Where(entities.Contains)
            .Select(name => $"{name}: the document has a schema with the name of an entity, so an endpoint gives or takes "
                + $"the entity. Map the entity to a {name}Dto and use the DTO in the endpoint.")
            .ToList();

        // Assert
        entities.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
    }

    [Test]
    public async Task each_operation_named_list_returns_a_page()
    {
        // Arrange
        var root = await LoadDocumentAsync();

        // Act
        var lists = Operations(root)
            .Where(o => Text(o.Operation["operationId"])?.EndsWith("List", StringComparison.Ordinal) == true)
            .ToList();
        var gaps = lists
            .Where(o => o.Operation["responses"]?["200"] is not { } ok
                || ok["headers"]?["X-Pagination"] is null
                || Text(ok["content"]?["application/json"]?["schema"]?["type"]) != "array")
            .Select(o => $"{o.Name}: its name ends in List, so the SPA reads the X-Pagination header of its PagedList. "
                + "Return the PagedList with the header, or give the operation a name that does not end in List, such as "
                + "<Entity>Page.")
            .ToList();

        // Assert
        lists.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
    }

    private static string? SchemaName(JsonNode? schema)
        => Text(schema?["$ref"] ?? schema?["items"]?["$ref"])?.Split('/')[^1];

    private static string? Text(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    // Reflection, a test: it reads the method of each named endpoint
    private static Dictionary<string, MethodInfo> EndpointMethods()
        => TestingWebApplicationFactory.Instance.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null && e.Metadata.OfType<MethodInfo>().Any())
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName, e => e.Metadata.OfType<MethodInfo>().First());

    private static EndpointReach Reach()
    {
        using var scope = TestingWebApplicationFactory.Instance.Services.CreateScope();
        return EndpointReach.Of(typeof(BaseEntity).Assembly, scope.ServiceProvider.GetRequiredService<AppDbContext>().Model);
    }
}
