namespace Recall.SharedTestHelpers.Fakes.Tenant;

using Recall.Server.Domain.Tenants.Dtos;
using LeanFake;

[Fake<TenantForCreationDto>(typeof(TenantRules))]
public sealed partial class FakeTenantForCreationDto;
