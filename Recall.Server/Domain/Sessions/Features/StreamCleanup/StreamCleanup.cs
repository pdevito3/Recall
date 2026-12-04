namespace Recall.Server.Domain.Sessions.Features;

using System.Net.ServerSentEvents;
using Cleanup;
using Dtos;
using MediatR;

public static class StreamCleanup
{
    public sealed record Query(string Id) : IRequest<IAsyncEnumerable<SseItem<CleanupEventDto>>>;

    public sealed class Handler(CleanupWatch watch) : IRequestHandler<Query, IAsyncEnumerable<SseItem<CleanupEventDto>>>
    {
        public Task<IAsyncEnumerable<SseItem<CleanupEventDto>>> Handle(Query request, CancellationToken cancellationToken)
            => Task.FromResult(watch.EventsOfAsync(request.Id, cancellationToken));
    }
}
