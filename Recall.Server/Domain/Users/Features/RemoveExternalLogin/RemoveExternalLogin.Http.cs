namespace Recall.Server.Domain.Users.Features;

using Dtos;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Resources.Entrypoints.Http;

public sealed class RemoveExternalLoginEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder versionedGroup) => versionedGroup
        .MapDelete("/me/external-logins", Handle)
        .WithName("RemoveExternalLogin")
        .WithTags("ExternalLogins")
        .MapToApiVersion(ApiVersions.V1)
        .RequireAuthorization()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesValidationProblem(StatusCodes.Status409Conflict);

    /// <summary>
    /// Removes a link of the caller, named by its issuer and subject. A link that is gone also gives 204. It is refused when the tenant
    /// would keep no Admin who can sign in and manage access. Only a person signed in to Recall can remove one.
    /// </summary>
    public static async Task<NoContent> Handle([FromBody] ExternalLoginForRemovalDto dto, IMediator mediator, CancellationToken cancellationToken)
    {
        await mediator.Send(new RemoveExternalLogin.Command(dto.Issuer, dto.Subject), cancellationToken);
        return TypedResults.NoContent();
    }
}
