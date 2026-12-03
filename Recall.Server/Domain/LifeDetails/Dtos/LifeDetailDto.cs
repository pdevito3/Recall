namespace Recall.Server.Domain.LifeDetails.Dtos;

public sealed record LifeDetailDto
{
    public string Id { get; init; } = default!;
    public string Text { get; init; } = default!;
    public uint Version { get; init; }
}
