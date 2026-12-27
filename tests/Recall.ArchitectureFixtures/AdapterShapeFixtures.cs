// Each type in this file is a fixture for the adapter shape rules of EntrypointBoundaryTests. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Domain.Things.Features;

using System.ComponentModel;
using Recall.Server.Resources.Entrypoints.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ModelContextProtocol.Server;

public class LooseThingEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup)
    {
        Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> filter = async (context, next) => await next(context);
        versionedGroup.MapGet("/things/{id:int}/loose", Handle).AddEndpointFilter(async (context, next) => await next(context)).AddEndpointFilter(filter);
        versionedGroup.MapPost("/things/{id}/accept", Accept);
    }

    public static Task<IResult> Handle(int id) => Task.FromResult(Results.Ok(id));

    public static Task<IResult> Accept(string id) => Task.FromResult(Results.Ok(id));
}

public sealed class ThingRoutes : IEndpoint
{
    void IEndpoint.Map(IEndpointRouteBuilder versionedGroup)
    {
        versionedGroup.MapGet("/things/{id}/parts/{partId:guid}", (string id, Guid partId) => Results.Ok(id + partId));
        versionedGroup.Map("/things/count", Count);
        versionedGroup.Map("/things/none", Results.NoContent);
        Action<IEndpointRouteBuilder> mapNotes = group => group.Map("/things/{id:long}/notes", Results.NoContent);
        mapNotes(versionedGroup);

        static IResult Count() => Results.Ok(0);
    }
}

[McpServerToolType]
public static class ShapelessThingTool
{
    [McpServerTool(Name = "list_things")]
    public static List<ThingDto> Handle(string filter, IReadOnlyList<string> ids, CancellationToken cancellationToken)
        => [new ThingDto { Id = filter }, .. ids.Select(id => new ThingDto { Id = id })];
}

[McpServerToolType]
public static class ThingTools
{
    [McpServerTool(Name = "count_things", UseStructuredContent = true)]
    [Description("Counts the things.")]
    public static ThingDto Handle() => new() { Id = "count" };
}
