namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;

public static class GetLifeDetail
{
    public sealed record Query(string Id) : IRequest<LifeDetailDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, LifeDetailDto>
    {
        public async Task<LifeDetailDto> Handle(Query request, CancellationToken cancellationToken)
        {
            Activity.Current?.SetTag("app.life_detail_id", request.Id);

            var detail = await dbContext.LifeDetails
                .TagWithOperationCallSite("life_details.get")
                .AsNoTracking()
                .GetById(request.Id, cancellationToken);
            return detail.ToLifeDetailDto();
        }
    }
}
