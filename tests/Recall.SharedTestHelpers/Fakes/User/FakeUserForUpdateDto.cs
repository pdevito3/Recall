namespace Recall.SharedTestHelpers.Fakes.User;

using Recall.Server.Domain.Users.Dtos;
using LeanFake;

[Fake<UserForUpdateDto>(typeof(UserRules))]
public sealed partial class FakeUserForUpdateDto
{
    private static uint Version(Gen g) => 0;
}
