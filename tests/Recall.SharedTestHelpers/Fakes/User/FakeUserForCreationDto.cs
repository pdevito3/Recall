namespace Recall.SharedTestHelpers.Fakes.User;

using Recall.Server.Domain.Users.Dtos;
using LeanFake;

[Fake<UserForCreationDto>(typeof(UserRules))]
public sealed partial class FakeUserForCreationDto
{
    // A user adds to their own tenant, so the default request names no tenant.
    private static string? TenantId(Gen g) => null;
}
