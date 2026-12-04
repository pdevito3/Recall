namespace Recall.Server.Domain.ModelProviders.Mappings;

using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class ModelProviderMapper
{
    public static ModelProviderDto ToDto(this ModelProvider provider, ApiKeyProtector keys, bool isActive)
        => provider.ToModelProviderDtoWithoutKeyState(isActive) with
        {
            KeyState = ApiKeyProtector.StateOf(keys.Read(provider.ProtectedApiKey)).ToString(),
        };

    [MapperIgnoreSource(nameof(ModelProvider.TenantId))]
    [MapperIgnoreSource(nameof(ModelProvider.ProtectedApiKey))]
    [MapperIgnoreSource(nameof(ModelProvider.ActivatedOn))]
    [MapperIgnoreSource(nameof(ModelProvider.TranscriptionModel))]
    [MapperIgnoreSource(nameof(ModelProvider.TranscriptionChosenOn))]
    [MapperIgnoreSource(nameof(ModelProvider.LastModifiedOn))]
    [MapperIgnoreSource(nameof(ModelProvider.IsDeleted))]
    [MapperIgnoreSource(nameof(ModelProvider.DomainEvents))]
    [MapperIgnoreTarget(nameof(ModelProviderDto.KeyState))]
    private static partial ModelProviderDto ToModelProviderDtoWithoutKeyState(this ModelProvider provider, bool isActive);
}
