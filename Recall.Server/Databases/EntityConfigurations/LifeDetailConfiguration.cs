namespace Recall.Server.Databases.EntityConfigurations;

using Domain;
using Domain.LifeDetails;
using Domain.Sessions;
using Domain.Tenants;
using Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public sealed class LifeDetailConfiguration : IEntityTypeConfiguration<LifeDetail>
{
    public void Configure(EntityTypeBuilder<LifeDetail> builder)
    {
        builder.HasKey(e => e.Id).ForStaleVersion();
        builder.Property(e => e.Id).HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.TenantId).IsRequired().HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.UserId).IsRequired().HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.Text).IsRequired().HasMaxLength(LifeDetailText.MaxLength);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.ClientNoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasIndex(e => new { e.UserId, e.Id });
        builder.HasIndex(e => e.TenantId);
    }
}

public sealed class LifeDetailProposalConfiguration : IEntityTypeConfiguration<LifeDetailProposal>
{
    public void Configure(EntityTypeBuilder<LifeDetailProposal> builder)
    {
        builder.HasKey(e => e.Id).ForStaleVersion();
        builder.Property(e => e.Id).HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.TenantId).IsRequired().HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.UserId).IsRequired().HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.TargetId).HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.SourceSessionId).HasMaxLength(EntityId.MaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(10);
        builder.Property(e => e.Text).HasMaxLength(LifeDetailText.MaxLength);
        builder.Ignore(e => e.Change);

        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.ClientNoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientNoAction);

        // LD-12: the delete of a Life detail and the delete of a Session remove their proposals in their save. Neither key
        // cascades: a cascade key would make the Life detail the owner of the proposal in the audit log, and a proposal is a
        // root of its own. A save that leaves a proposal, as a Cleanup that saved after the load of the delete does, fails on
        // the key as a stale version (DatabaseConflict).
        builder.HasOne<LifeDetail>().WithMany().HasForeignKey(e => e.TargetId).OnDelete(DeleteBehavior.ClientNoAction);
        builder.HasOne<Session>().WithMany().HasForeignKey(e => e.SourceSessionId).OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasIndex(e => new { e.UserId, e.Id });
        builder.HasIndex(e => e.TargetId);
        builder.HasIndex(e => e.SourceSessionId);
        builder.HasIndex(e => e.TenantId);
    }
}
