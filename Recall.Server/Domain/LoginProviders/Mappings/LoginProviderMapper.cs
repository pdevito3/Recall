namespace Recall.Server.Domain.LoginProviders.Mappings;

using Auth;
using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class LoginProviderMapper
{
    public static LoginProviderDto ToDto(this LoginProvider provider, IReadOnlyList<OidcProviderOptions> environment, LoginProviderSecret secrets)
    {
        var readable = secrets.Read(provider.ProtectedClientSecret) is not null;
        return provider.ToLoginProviderDtoWithoutState() with
        {
            State = provider.StateOf(environment, readable).ToString(),
            SecretState = (readable ? LoginProviderSecretState.Readable : LoginProviderSecretState.Unreadable).ToString(),
        };
    }

    [MapperIgnoreSource(nameof(LoginProviderForCreationDto.Id))]
    [MapperIgnoreSource(nameof(LoginProviderForCreationDto.ClientSecret))]
    public static partial LoginProviderForm ToForm(this LoginProviderForCreationDto dto);

    [MapperIgnoreSource(nameof(LoginProviderForUpdateDto.ClientSecret))]
    [MapperIgnoreSource(nameof(LoginProviderForUpdateDto.Version))]
    public static partial LoginProviderForm ToForm(this LoginProviderForUpdateDto dto);

    [MapperIgnoreSource(nameof(LoginProvider.ProtectedClientSecret))]
    [MapperIgnoreTarget(nameof(LoginProviderDto.State))]
    [MapperIgnoreTarget(nameof(LoginProviderDto.SecretState))]
    private static partial LoginProviderDto ToLoginProviderDtoWithoutState(this LoginProvider provider);
}
