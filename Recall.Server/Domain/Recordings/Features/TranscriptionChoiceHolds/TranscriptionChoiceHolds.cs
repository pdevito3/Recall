namespace Recall.Server.Domain.Recordings.Features;

using Databases;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ModelProviders;

public static class TranscriptionChoiceHolds
{
    public sealed record Query(string ModelProviderId, uint Version) : IRequest<bool>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, bool>
    {
        public async Task<bool> Handle(Query request, CancellationToken cancellationToken)
        {
            var now = await dbContext.ModelProviders.AsNoTracking()
                .TagWithOperationCallSite("recordings.transcribe.choice_holds")
                .TranscriptionFirst()
                .Select(p => new { p.Id, p.Version })
                .FirstOrDefaultAsync(cancellationToken);
            return now is not null && now.Id == request.ModelProviderId && now.Version == request.Version;
        }
    }
}
