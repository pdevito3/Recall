namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Mappings;
using MediatR;
using Resources;
using Serilog;

public static class UpdateLifeDetail
{
    public sealed record Command(string Id, LifeDetailForUpdateDto Dto) : IRequest<LifeDetailDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, LifeDetailDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<LifeDetailDto> Handle(Command request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.life_detail_id", request.Id);

            var detail = await dbContext.LifeDetails
                .TagWithOperationCallSite("life_details.update.load")
                .GetById(request.Id, cancellationToken);
            detail.Rewrite(LifeDetailText.Of(request.Dto.Text, LifeDetail.TextField), request.Dto.Version);
            await dbContext.SaveChangesAsync(cancellationToken);

            _logger.Here().Information("Updated life detail {LifeDetailId}", detail.Id);
            return detail.ToLifeDetailDto();
        }
    }
}
