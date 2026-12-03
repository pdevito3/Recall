namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Resources;
using Serilog;

public static class AddLifeDetail
{
    public sealed record Command(LifeDetailForCreationDto Dto) : IRequest<LifeDetailDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Command, LifeDetailDto>
    {
        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<LifeDetailDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var owner = dbContext.RequireJournalOwner();
            var text = LifeDetailText.Of(request.Dto.Text, LifeDetail.TextField);

            // LD-3 counts the Life details of the User, so two adds in one lock cannot both pass at the limit.
            var detail = await RootLock.LifeDetails.RunExclusiveAsync(dbContext, owner.UserId, async ct =>
            {
                var held = await dbContext.LifeDetails
                    .TagWithOperationCallSite("life_details.add.count")
                    .CountAsync(ct);
                var added = LifeDetail.Create(owner.TenantId, owner.UserId, text, held);
                await dbContext.LifeDetails.AddAsync(added, ct);
                await dbContext.SaveChangesAsync(ct);
                return added;
            }, cancellationToken);

            Activity.Current?.SetTag("app.life_detail_id", detail.Id);
            _logger.Here().Information("Added life detail {LifeDetailId}", detail.Id);
            return detail.ToLifeDetailDto();
        }
    }
}
