namespace Recall.UnitTests.Domain.Users;

using Recall.Server.Auth;
using Recall.Server.Domain.Users;
using Recall.Server.Domain.Users.Mappings;
using Recall.SharedTestHelpers.EntityGraphs;
using Shouldly;

/// <summary>
/// The SPA shows the Users link, the login providers, and the model providers from the flags of the user DTO, so the
/// flags follow the permissions that the user holds, in the map of one record and in a row of the list query.
/// </summary>
public class UserMapperTests
{
    [Test]
    [Arguments("Member", null, null, false, false, false)]
    [Arguments("Member", "read_users", null, true, false, false)]
    [Arguments("Auditor", null, null, true, false, false)]
    [Arguments("UserManager", null, null, true, true, false)]
    [Arguments("Admin", null, null, true, true, true)]
    [Arguments("Admin", null, "manage_model_providers", true, true, false)]
    [Arguments("Admin", null, "read_users", false, true, true)]
    public void the_flags_follow_the_permissions_of_the_user(
        string role, string? added, string? removed, bool canReadUsers, bool canManageUserAccess, bool canManageModelProviders)
    {
        // Arrange
        TestGraph.Start(out _).AddTenant(out _).AddUser(out var user, u => u.Roles = role == "Member" ? [] : [role]);
        if (added is not null)
            user.AddPermission(Permission.Of(added));
        if (removed is not null)
            user.RemovePermission(Permission.Of(removed));
        var caller = Caller.AllTenantsManager.Instance;

        // Act
        var record = user.ToUserDto(caller, loginName: null);
        var rows = new[] { user }.AsQueryable().ToUserDtoQueryable().ToList();
        rows.AddAllowedActions(caller, new Dictionary<string, LoginName>());

        // Assert
        foreach (var dto in new[] { record, rows.Single() })
        {
            dto.CanReadUsers.ShouldBe(canReadUsers);
            dto.CanManageUserAccess.ShouldBe(canManageUserAccess);
            dto.CanManageModelProviders.ShouldBe(canManageModelProviders);
        }
    }
}
