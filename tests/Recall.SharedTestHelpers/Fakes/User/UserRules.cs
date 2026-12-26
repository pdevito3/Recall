namespace Recall.SharedTestHelpers.Fakes.User;

using Recall.Server.Domain.Users;
using LeanFake;

/// <summary>
/// The one definition of a realistic user. Each method is named for the property that it fills.
/// The shape fakes and the entity graph blueprint use these methods, so a change here reaches all of them.
/// </summary>
public static class UserRules
{
    public static string FirstName(Gen g) => g.Name.FirstName();
    public static string LastName(Gen g) => g.Name.LastName();
    public static string Identifier(Gen g) => g.Random.Guid().ToString();
    public static string Email(Gen g) => g.Internet.Email();
    public static string Username(Gen g) => g.Internet.UserName();
    public static IReadOnlyList<string> Roles(Gen g) => g.PickRandom(UserRole.ListNames(), g.Random.Int(0, UserRole.ListNames().Count)).ToList();
}
