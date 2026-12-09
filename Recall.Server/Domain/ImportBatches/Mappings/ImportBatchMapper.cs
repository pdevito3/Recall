namespace Recall.Server.Domain.ImportBatches.Mappings;

using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class ImportBatchMapper
{
    public static ImportBatchDto ToImportBatchDto(this ImportBatch batch, int entryCount)
        => batch.ToImportBatchDtoWithoutResult(entryCount) with
        {
            Result = batch.State == ImportBatchState.Accepted ? batch.Result.ToImportAcceptResultDto() : null,
        };

    public static ImportEntryDto ToImportEntryDto(this ImportEntry entry, ImportBatch batch)
        => entry.ToImportEntryForAgentDto(batch).ToImportEntryDto(entry.RawAtAccept());

    public static ImportEntryForAgentDto ToImportEntryForAgentDto(this ImportEntry entry, ImportBatch batch)
        => entry.ToImportEntryForAgentDtoWithoutBatch() with
        {
            IsRejected = entry.IsRejectedIn(batch),
            StartsAt = entry.StartIn(batch),
        };

    public static ImportPutResultDto ToImportPutResultDto(this ImportPut put, ImportBatch batch) => put.ToImportPutResultDto(batch.Version);

    public static ImportRemoveResultDto ToImportRemoveResultDto(this ImportRemove remove, ImportBatch batch) => remove.ToImportRemoveResultDto(batch.Version);

    [MapperIgnoreSource(nameof(ImportBatch.TenantId))]
    [MapperIgnoreSource(nameof(ImportBatch.UserId))]
    [MapperIgnoreSource(nameof(ImportBatch.Days))]
    [MapperIgnoreSource(nameof(ImportBatch.Result))]
    [MapperIgnoreSource(nameof(ImportBatch.LastModifiedOn))]
    [MapperIgnoreSource(nameof(ImportBatch.IsDeleted))]
    [MapperIgnoreSource(nameof(ImportBatch.DomainEvents))]
    [MapperIgnoreTarget(nameof(ImportBatchDto.Result))]
    private static partial ImportBatchDto ToImportBatchDtoWithoutResult(this ImportBatch batch, int entryCount);

    [MapProperty(nameof(ImportPut.Results), nameof(ImportPutResultDto.Outcomes))]
    [MapperIgnoreSource(nameof(ImportPut.Added))]
    private static partial ImportPutResultDto ToImportPutResultDto(this ImportPut put, uint version);

    [MapProperty(nameof(ImportRemove.Results), nameof(ImportRemoveResultDto.Outcomes))]
    [MapperIgnoreSource(nameof(ImportRemove.Removed))]
    private static partial ImportRemoveResultDto ToImportRemoveResultDto(this ImportRemove remove, uint version);

    private static partial ImportAcceptResultDto ToImportAcceptResultDto(this ImportAcceptResult result);

    private static partial ImportEntryDto ToImportEntryDto(this ImportEntryForAgentDto entry, string document);

    [MapProperty(nameof(@ImportEntry.Agent.Date), nameof(ImportEntryForAgentDto.Date))]
    [MapProperty(nameof(@ImportEntry.Agent.Position), nameof(ImportEntryForAgentDto.Position))]
    [MapProperty(nameof(@ImportEntry.Agent.Time), nameof(ImportEntryForAgentDto.Time))]
    [MapProperty(nameof(@ImportEntry.Agent.TimeZone), nameof(ImportEntryForAgentDto.TimeZone))]
    [MapProperty(nameof(@ImportEntry.Agent.Raw), nameof(ImportEntryForAgentDto.Raw))]
    [MapProperty(nameof(@ImportEntry.Agent.Moods), nameof(ImportEntryForAgentDto.Moods))]
    [MapProperty(nameof(@ImportEntry.Agent.Topics), nameof(ImportEntryForAgentDto.Topics))]
    [MapperIgnoreSource(nameof(ImportEntry.Id))]
    [MapperIgnoreSource(nameof(ImportEntry.BatchId))]
    [MapperIgnoreSource(nameof(ImportEntry.Batch))]
    [MapperIgnoreSource(nameof(ImportEntry.UserId))]
    [MapperIgnoreSource(nameof(ImportEntry.Version))]
    [MapperIgnoreSource(nameof(ImportEntry.LastModifiedOn))]
    [MapperIgnoreSource(nameof(ImportEntry.IsDeleted))]
    [MapperIgnoreSource(nameof(ImportEntry.DomainEvents))]
    [MapperIgnoreTarget(nameof(ImportEntryForAgentDto.IsRejected))]
    [MapperIgnoreTarget(nameof(ImportEntryForAgentDto.StartsAt))]
    private static partial ImportEntryForAgentDto ToImportEntryForAgentDtoWithoutBatch(this ImportEntry entry);

    private static partial ImportReviewDto ToImportReviewDto(this ImportReview review);

    private static string? MapTime(TimeOnly? time) => ImportTimeOfDay.Text(time);
}
