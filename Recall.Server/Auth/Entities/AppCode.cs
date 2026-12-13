namespace Recall.Server.Auth.Entities;

using Domain;
using Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

[NotAudited("A one-time code of a native login or of an OAuth consent. A row holds a hash and no business data, and it lives for minutes.")]
public sealed record AppCode
{
    public const int ClientIdMaxLength = 100;

    public required string CodeHash { get; init; }
    public required string UserId { get; init; }
    public required string LoginMode { get; init; }
    public required string RedirectUri { get; init; }
    public required string Challenge { get; init; }
    public string? ClientState { get; init; }

    /// <summary>The OAuth client of a consent, with <see cref="Grant"/>. Both are null on a code of the native app.</summary>
    public string? ClientId { get; init; }

    /// <summary>The <see cref="Domain.Users.TokenGrant.Encode"/> text that the person picked on the consent page.</summary>
    public string? Grant { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public override string ToString() => "[app code]";
}

public sealed class AppCodeConfiguration : IEntityTypeConfiguration<AppCode>
{
    public void Configure(EntityTypeBuilder<AppCode> builder)
    {
        builder.ToTable("auth_app_codes", table =>
            table.HasCheckConstraint("ck_auth_app_codes_client", "(client_id IS NULL) = (\"grant\" IS NULL)"));
        builder.HasKey(e => e.CodeHash);
        builder.Property(e => e.CodeHash).HasMaxLength(AuthSession.HashLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.UserId).HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.LoginMode).HasMaxLength(AuthSession.LoginModeMaxLength);
        builder.Property(e => e.RedirectUri).HasMaxLength(LoginAttempt.NativeRedirectMaxLength);
        builder.Property(e => e.Challenge).HasMaxLength(LoginAttempt.NativeChallengeMaxLength);
        builder.Property(e => e.ClientState).HasMaxLength(LoginAttempt.NativeStateMaxLength);
        builder.Property(e => e.ClientId).HasMaxLength(AppCode.ClientIdMaxLength);
        builder.Property(e => e.Grant).HasMaxLength(AuthSession.GrantMaxLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasIndex(e => e.ExpiresAt);
    }
}
