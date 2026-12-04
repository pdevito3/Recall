namespace Recall.Server.Resources.Storage.Features;

using MediatR;

public static class GetFileStoreStatus
{
    public sealed record Query : IRequest<FileStoreStatusDto>;

    public sealed class Handler(FileStoreHealthCheck check) : IRequestHandler<Query, FileStoreStatusDto>
    {
        public async Task<FileStoreStatusDto> Handle(Query request, CancellationToken cancellationToken)
            => new(await check.TakesWritesAsync(cancellationToken));
    }
}
