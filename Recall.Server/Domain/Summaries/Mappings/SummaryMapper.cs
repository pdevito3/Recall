namespace Recall.Server.Domain.Summaries.Mappings;

using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class SummaryMapper
{
    public static SummaryDto ToSummaryDto(this Summary? summary, PeriodKey key, SourceState sources)
    {
        var status = summary?.StatusFor(sources) ?? SummaryStatus.Missing;
        return key.ToSummaryDtoWithoutStatus(sources.Count) with
        {
            Id = status == SummaryStatus.Missing ? null : summary!.Id,
            Status = status.ToString(),
            Failure = (status is SummaryStatus.Failed or SummaryStatus.Stale ? summary!.Failure : SummaryFailure.None).ToString(),
            Content = status is SummaryStatus.Ready or SummaryStatus.Stale ? summary!.Content ?? string.Empty : string.Empty,
            GeneratedAt = status is SummaryStatus.Ready or SummaryStatus.Stale ? summary!.GeneratedAt : null,
        };
    }

    [MapProperty(nameof(PeriodKey.Start), nameof(SummaryDto.PeriodDate))]
    [MapProperty(nameof(PeriodKey.Last), nameof(SummaryDto.PeriodLastDate))]
    [MapperIgnoreSource(nameof(PeriodKey.End))]
    [MapperIgnoreSource(nameof(PeriodKey.SourcePeriod))]
    [MapperIgnoreTarget(nameof(SummaryDto.Id))]
    [MapperIgnoreTarget(nameof(SummaryDto.Status))]
    [MapperIgnoreTarget(nameof(SummaryDto.Failure))]
    [MapperIgnoreTarget(nameof(SummaryDto.Content))]
    [MapperIgnoreTarget(nameof(SummaryDto.GeneratedAt))]
    private static partial SummaryDto ToSummaryDtoWithoutStatus(this PeriodKey key, int sourceCount);
}
