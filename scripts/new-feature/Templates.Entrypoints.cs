internal static partial class Templates
{
    private static string HttpHeader(Spec s, params string[] usings) => $$"""
        namespace {{s.Names.Ns}}.Features;

        {{string.Join("\n", usings.Select(u => $"using {u};"))}}
        """;

    public static string AddHttp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{HttpHeader(s, "Dtos", "MediatR", "Microsoft.AspNetCore.Http.HttpResults", "Resources.Entrypoints.Http")}}

            public sealed class Add{{n.Entity}}Endpoint : IEndpoint
            {
                public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
                    .MapPost("/{{n.KebabPlural}}", Handle)
                    .WithName("Add{{n.Entity}}")
                    .WithTags("{{n.Plural}}")
                    .MapToApiVersion(ApiVersions.V1)
                    .RequireAuthorization()
                    .ProducesValidationProblem()
                    .ProducesProblem(StatusCodes.Status403Forbidden)
                    .ProducesProblem(StatusCodes.Status404NotFound)
                    .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);

                /// <summary>
                /// Adds {{n.A}} {{n.Words}} to the tenant of the caller.
                /// </summary>
                public static async Task<CreatedAtRoute<{{n.Entity}}Dto>> Handle(
                    {{n.Entity}}ForCreationDto dto,
                    IMediator mediator,
                    CancellationToken cancellationToken)
                {
                    var result = await mediator.Send(new Add{{n.Entity}}.Command(dto), cancellationToken);
                    return TypedResults.CreatedAtRoute(result, "Get{{n.Entity}}", new { id = result.Id });
                }
            }
            """;
    }

    public static string GetHttp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{HttpHeader(s, "Dtos", "MediatR", "Microsoft.AspNetCore.Http.HttpResults", "Resources.Entrypoints.Http")}}

            public sealed class Get{{n.Entity}}Endpoint : IEndpoint
            {
                public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
                    .MapGet("/{{n.KebabPlural}}/{id}", Handle)
                    .WithName("Get{{n.Entity}}")
                    .WithTags("{{n.Plural}}")
                    .MapToApiVersion(ApiVersions.V1)
                    .RequireAuthorization()
                    .ProducesProblem(StatusCodes.Status404NotFound);

                /// <summary>
                /// Gets one {{n.Words}} by ID.
                /// </summary>
                public static async Task<Ok<{{n.Entity}}Dto>> Handle(string id, IMediator mediator, CancellationToken cancellationToken)
                {
                    var result = await mediator.Send(new Get{{n.Entity}}.Query(id), cancellationToken);
                    return TypedResults.Ok(result);
                }
            }
            """;
    }

    public static string ListHttp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{HttpHeader(s, "System.ComponentModel.DataAnnotations", "Dtos", "MediatR", "Microsoft.AspNetCore.Http.HttpResults", "Resources", "Resources.Entrypoints.Http")}}

            public sealed class Get{{n.Entity}}ListEndpoint : IEndpoint
            {
                public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
                    .MapGet("/{{n.KebabPlural}}", Handle)
                    .WithName("Get{{n.Entity}}List")
                    .WithTags("{{n.Plural}}")
                    .MapToApiVersion(ApiVersions.V1)
                    .RequireAuthorization()
                    .ProducesValidationProblem();

                /// <summary>
                /// Gets a page of {{n.WordsPlural}}.
                /// </summary>
                public static async Task<Ok<PagedList<{{n.Entity}}Dto>>> Handle(
                    [MaxLength(CustomQueryKitConfiguration.FilterMaxLength)] string? filters,
                    string? sortOrder,
                    [Range(1, BasePaginationParameters.MaxPageNumber)] int? pageNumber,
                    [Range(1, int.MaxValue)] int? pageSize,
                    IMediator mediator,
                    CancellationToken cancellationToken)
                {
                    var parameters = {{n.Entity}}ParametersDto.From(pageNumber, pageSize, filters, sortOrder);

                    var result = await mediator.Send(new Get{{n.Entity}}List.Query(parameters), cancellationToken);
                    return TypedResults.Ok(result);
                }
            }
            """;
    }

    public static string UpdateHttp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{HttpHeader(s, "Dtos", "MediatR", "Microsoft.AspNetCore.Http.HttpResults", "Resources.Entrypoints.Http")}}

            public sealed class Update{{n.Entity}}Endpoint : IEndpoint
            {
                public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
                    .MapPut("/{{n.KebabPlural}}/{id}", Handle)
                    .WithName("Update{{n.Entity}}")
                    .WithTags("{{n.Plural}}")
                    .MapToApiVersion(ApiVersions.V1)
                    .RequireAuthorization()
                    .ProducesProblem(StatusCodes.Status403Forbidden)
                    .ProducesProblem(StatusCodes.Status404NotFound)
                    .ProducesValidationProblem()
                    .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
                    .ProducesValidationProblem(StatusCodes.Status409Conflict);

                /// <summary>
                /// Updates {{n.A}} {{n.Words}}.
                /// </summary>
                public static async Task<Ok<{{n.Entity}}Dto>> Handle(
                    string id,
                    {{n.Entity}}ForUpdateDto dto,
                    IMediator mediator,
                    CancellationToken cancellationToken)
                {
                    var result = await mediator.Send(new Update{{n.Entity}}.Command(id, dto), cancellationToken);
                    return TypedResults.Ok(result);
                }
            }
            """;
    }

    public static string DeleteHttp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{HttpHeader(s, "MediatR", "Microsoft.AspNetCore.Http.HttpResults", "Resources.Entrypoints.Http")}}

            public sealed class Delete{{n.Entity}}Endpoint : IEndpoint
            {
                public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
                    .MapDelete("/{{n.KebabPlural}}/{id}", Handle)
                    .WithName("Delete{{n.Entity}}")
                    .WithTags("{{n.Plural}}")
                    .MapToApiVersion(ApiVersions.V1)
                    .RequireAuthorization()
                    .ProducesProblem(StatusCodes.Status403Forbidden)
                    .ProducesProblem(StatusCodes.Status404NotFound)
                    .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
                    .ProducesValidationProblem(StatusCodes.Status409Conflict);

                /// <summary>
                /// Deletes {{n.A}} {{n.Words}}.
                /// </summary>
                public static async Task<NoContent> Handle(string id, IMediator mediator, CancellationToken cancellationToken)
                {
                    await mediator.Send(new Delete{{n.Entity}}.Command(id), cancellationToken);
                    return TypedResults.NoContent();
                }
            }
            """;
    }

    private static string McpHeader(Spec s, string feature, params string[] usings) => $$"""
        namespace {{s.Names.Ns}}.Features;

        {{string.Join("\n", usings.Select(u => $"using {u};"))}}

        /// <summary>
        /// The MCP tool of <see cref="{{feature}}"/>. The SDK resolves <see cref="IMediator"/> from the request services,
        /// so it is not in the input schema. <c>McpDomainErrors</c> maps the domain exceptions to tool errors.
        /// </summary>
        """;

    private static string ToolParameter(Spec s, Field f)
    {
        var description = $"[Description(\"{EscapeForCs(Texts.ToolParameter(s, f))}\")]";
        return f.Optional ? $"{description} string? {f.Camel} = null," : $"{description} {f.Type} {f.Camel},";
    }

    private static List<string> ToolParameters(Spec s, bool forUpdate)
    {
        var fields = forUpdate ? s.Updatable.ToList() : s.Fields.ToList();
        var lines = new List<string> { "IMediator mediator," };
        if (forUpdate)
            lines.Add($"[Description(\"The {s.Names.Words} ID, for example {s.Names.Prefix}_0199f0c1a2b37c4d8e9f0a1b2c3d4e5f.\")] string id,");
        lines.AddRange(fields.Where(f => !f.Optional).Select(f => ToolParameter(s, f)));
        if (forUpdate)
            lines.Add($"[Description(\"The version of the {s.Names.Words} that get_{s.Names.Snake} gave. If the {s.Names.Words} changed after that, the tool gives the aborted error.\")] uint version,");
        lines.Add("CancellationToken cancellationToken,");
        lines.AddRange(fields.Where(f => f.Optional).Select(f => ToolParameter(s, f)));
        lines[^1] = lines[^1].TrimEnd(',');
        return lines;
    }

    private static string ToolDto(Spec s, string dto, bool forUpdate)
    {
        var values = (forUpdate ? s.Updatable : s.Fields).Select(f => $"{f.Name} = {f.Camel},").ToList();
        if (forUpdate)
            values.Add("Version = version,");
        return $$"""
            new {{dto}}
            {
            {{Block(values, 4)}}
            }
            """;
    }

    public static string AddMcp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{McpHeader(s, $"Add{n.Entity}", "System.ComponentModel", "Domain.Users", "Dtos", "MediatR", "ModelContextProtocol.Server", "Resources.Entrypoints.Mcp")}}
            [McpServerToolType]
            public static class Add{{n.Entity}}Tool
            {
                [McpServerTool(Name = "add_{{n.Snake}}", Destructive = false, UseStructuredContent = true)]
                [ToolAccess(Permission.Names.{{n.Permission}})]
                [Description("{{EscapeForCs(Texts.AddTool(s))}}")]
                public static Task<{{n.Entity}}Dto> Handle(
            {{Block(ToolParameters(s, forUpdate: false), 8)}})
                    => mediator.Send(new Add{{n.Entity}}.Command(
            {{Block([ToolDto(s, $"{n.Entity}ForCreationDto", forUpdate: false)], 12)}}),
                        cancellationToken);
            }
            """;
    }

    public static string GetMcp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{McpHeader(s, $"Get{n.Entity}", "System.ComponentModel", "Dtos", "MediatR", "ModelContextProtocol.Server", "Resources.Entrypoints.Mcp")}}
            [McpServerToolType]
            public static class Get{{n.Entity}}Tool
            {
                [McpServerTool(Name = "get_{{n.Snake}}", ReadOnly = true, UseStructuredContent = true)]
                [ToolAccess(ToolAccessKind.Read)]
                [Description("{{EscapeForCs(Texts.GetTool(s))}}")]
                public static Task<{{n.Entity}}Dto> Handle(
                    IMediator mediator,
                    [Description("The {{n.Words}} ID, for example {{n.Prefix}}_0199f0c1a2b37c4d8e9f0a1b2c3d4e5f.")] string id,
                    CancellationToken cancellationToken)
                    => mediator.Send(new Get{{n.Entity}}.Query(id), cancellationToken);
            }
            """;
    }

    public static string ListMcp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{McpHeader(s, $"Get{n.Entity}List", "System.ComponentModel", "Dtos", "MediatR", "ModelContextProtocol.Server", "Resources.Entrypoints.Mcp")}}
            [McpServerToolType]
            public static class Get{{n.Entity}}ListTool
            {
                [McpServerTool(Name = "list_{{n.SnakePlural}}", ReadOnly = true, UseStructuredContent = true)]
                [ToolAccess(ToolAccessKind.Read)]
                [Description("{{EscapeForCs(Texts.ListTool(s))}}")]
                public static async Task<McpPage<{{n.Entity}}Dto>> Handle(
                    IMediator mediator,
                    CancellationToken cancellationToken,
                    [Description("The page number. The first page is 1. Leave it out for the first page.")] int? pageNumber = null,
                    [Description("The number of {{n.WordsPlural}} on a page, at least 1. Leave it out for the default size. A value more than the maximum gives the maximum. The result gives the size that was used.")] int? pageSize = null,
                    [Description("{{EscapeForCs(Texts.Filters(s))}}")] string? filters = null,
                    [Description("A QueryKit sort order, for example: -{{s.Title.Json}}")] string? sortOrder = null)
                {
                    var parameters = {{n.Entity}}ParametersDto.From(pageNumber, pageSize, filters, sortOrder);
                    var result = await mediator.Send(new Get{{n.Entity}}List.Query(parameters), cancellationToken);
                    return McpPage.From(result);
                }
            }
            """;
    }

    public static string UpdateMcp(Spec s)
    {
        var n = s.Names;
        return $$"""
            {{McpHeader(s, $"Update{n.Entity}", "System.ComponentModel", "Domain.Users", "Dtos", "MediatR", "ModelContextProtocol.Server", "Resources.Entrypoints.Mcp")}}
            [McpServerToolType]
            public static class Update{{n.Entity}}Tool
            {
                // An update overwrites the values, so the tool is not additive: the MCP spec says destructive.
                [McpServerTool(Name = "update_{{n.Snake}}", Destructive = true, Idempotent = true, UseStructuredContent = true)]
                [ToolAccess(Permission.Names.{{n.Permission}})]
                [Description("{{EscapeForCs(Texts.UpdateTool(s))}}")]
                public static Task<{{n.Entity}}Dto> Handle(
            {{Block(ToolParameters(s, forUpdate: true), 8)}})
                    => mediator.Send(new Update{{n.Entity}}.Command(id,
            {{Block([ToolDto(s, $"{n.Entity}ForUpdateDto", forUpdate: true)], 12)}}),
                        cancellationToken);
            }
            """;
    }
}
