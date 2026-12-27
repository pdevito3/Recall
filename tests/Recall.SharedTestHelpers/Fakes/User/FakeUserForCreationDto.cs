namespace Recall.SharedTestHelpers.Fakes.User;

using Recall.Server.Domain.Users.Dtos;
using LeanFake;

[Fake<UserForCreationDto>(typeof(UserRules))]
public sealed partial class FakeUserForCreationDto
{
    private static string? TenantId(Gen g) => null;
}
