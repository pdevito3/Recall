namespace Recall.SharedTestHelpers.Fakes.Tenant;

using Recall.Server.Domain.Tenants.Models;
using LeanFake;

[Fake<TenantForCreation>(typeof(TenantRules))]
public sealed partial class FakeTenantForCreation
{
    private static string? Id(Gen g) => null;
}
