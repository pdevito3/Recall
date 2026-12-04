namespace Recall.Server.Domain.ModelProviders.Features;

using Databases;
using Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// A person who owns a journal sees where a Cleanup sends the words, with no permission to manage the providers. It uses the
/// rule of <c>CleanupJob</c>: <see cref="ModelProviderQueries.ActiveFirst"/>.
/// </summary>
public static class GetActiveModelProvider
{
    public sealed record Query : IRequest<ActiveModelProviderDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, ActiveModelProviderDto>
    {
        public async Task<ActiveModelProviderDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();

            var active = await dbContext.ModelProviders.AsNoTracking()
                .TagWithOperationCallSite("model_providers.active")
                .ActiveFirst()
                .Select(p => p.Name)
                .FirstOrDefaultAsync(cancellationToken);

            return new ActiveModelProviderDto { Name = active };
        }
    }
}
