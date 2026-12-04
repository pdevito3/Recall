namespace Recall.Server.Domain.Users.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Resources.Entrypoints.Http;

public sealed class GetExternalLoginsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapGet("/me/external-logins", Handle)
        .WithName("GetExternalLogins")
        .WithTags("ExternalLogins")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesProblem(StatusCodes.Status403Forbidden);

    /// <summary>
    /// Gets the links of the caller to identities at providers, oldest first. Only a person signed in to Recall can read them.
    /// </summary>
    public static async Task<Ok<IReadOnlyList<ExternalLoginDto>>> Handle(IMediator mediator, CancellationToken cancellationToken)
        => TypedResults.Ok(await mediator.Send(new GetExternalLogins.Query(), cancellationToken));
}
