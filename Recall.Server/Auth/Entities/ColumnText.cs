namespace Recall.Server.Auth.Entities;

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

public static class SessionKindText
{
    public const string Web = "web";
    public const string Native = "native";
    public const string Pat = "pat";
    public const string OAuth = "oauth";
    public const int MaxLength = 10;

    public static IReadOnlyList<string> All { get; } = [Web, Native, Pat, OAuth];

    public static ValueConverter<SessionKind, string> Converter { get; } = new(
        kind => kind == SessionKind.Web ? Web : kind == SessionKind.Pat ? Pat : kind == SessionKind.OAuth ? OAuth : Native,
        text => text == Web ? SessionKind.Web : text == Pat ? SessionKind.Pat : text == OAuth ? SessionKind.OAuth : SessionKind.Native);

    public static string Of(SessionKind kind) => kind switch
    {
        SessionKind.Web => Web,
        SessionKind.Pat => Pat,
        SessionKind.OAuth => OAuth,
        _ => Native,
    };
}

public static class RevokeReasonText
{
    public const string Logout = "logout";
    public const string RefreshReplay = "refresh_replay";
    public const string RevokeOthers = "revoke_others";
    public const string TokenRevoked = "token_revoked";
    public const string TemporaryPassword = "temporary_password";
    public const string OwnerClaim = "owner_claim";
    public const int MaxLength = 20;

    public static IReadOnlyList<string> All { get; } = [Logout, RefreshReplay, RevokeOthers, TokenRevoked, TemporaryPassword, OwnerClaim];

    public static ValueConverter<RevokeReason, string> Converter { get; } = new(
        reason => reason == RevokeReason.Logout ? Logout
            : reason == RevokeReason.RefreshReplay ? RefreshReplay
            : reason == RevokeReason.TokenRevoked ? TokenRevoked
            : reason == RevokeReason.TemporaryPassword ? TemporaryPassword
            : reason == RevokeReason.OwnerClaim ? OwnerClaim
            : RevokeOthers,
        text => text == Logout ? RevokeReason.Logout
            : text == RefreshReplay ? RevokeReason.RefreshReplay
            : text == TokenRevoked ? RevokeReason.TokenRevoked
            : text == TemporaryPassword ? RevokeReason.TemporaryPassword
            : text == OwnerClaim ? RevokeReason.OwnerClaim
            : RevokeReason.RevokeOthers);
}
