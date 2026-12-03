namespace Recall.Server.Domain.LifeDetails.Mappings;

using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class LifeDetailMapper
{
    [MapperIgnoreSource(nameof(LifeDetail.TenantId))]
    [MapperIgnoreSource(nameof(LifeDetail.UserId))]
    [MapperIgnoreSource(nameof(LifeDetail.LastModifiedOn))]
    [MapperIgnoreSource(nameof(LifeDetail.IsDeleted))]
    [MapperIgnoreSource(nameof(LifeDetail.DomainEvents))]
    public static partial LifeDetailDto ToLifeDetailDto(this LifeDetail detail);
}
