namespace Recall.Server.Domain.UserSettings.Mappings;

using Dtos;
using Riok.Mapperly.Abstractions;

[Mapper]
public static partial class UserSettingMapper
{
    [MapProperty(nameof(@UserSetting.TimeZone.Mode), nameof(UserSettingDto.TimeZoneMode))]
    [MapProperty(nameof(@UserSetting.TimeZone.Zone), nameof(UserSettingDto.TimeZone))]
    [MapperIgnoreSource(nameof(UserSetting.TenantId))]
    [MapperIgnoreSource(nameof(UserSetting.UserId))]
    [MapperIgnoreSource(nameof(UserSetting.JournalZone))]
    [MapperIgnoreSource(nameof(UserSetting.Id))]
    [MapperIgnoreSource(nameof(UserSetting.LastModifiedOn))]
    [MapperIgnoreSource(nameof(UserSetting.IsDeleted))]
    [MapperIgnoreSource(nameof(UserSetting.DomainEvents))]
    public static partial UserSettingDto ToUserSettingDto(this UserSetting setting, string? syncEpoch);
}
