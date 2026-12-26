namespace Recall.SharedTestHelpers.Fakes.User;

using Recall.Server.Domain.Users.Dtos;
using LeanFake;
using Tenant;

[Fake<InitiateUserAndTenantDto>(typeof(UserRules))]
public sealed partial class FakeInitiateUserAndTenantDto
{
    private static string TenantName(Gen g) => TenantRules.Name(g);
}
