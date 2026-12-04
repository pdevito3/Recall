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

        builder.HasOne<LifeDetail>().WithMany().HasForeignKey(e => e.TargetId).OnDelete(DeleteBehavior.ClientNoAction);
        builder.HasOne<Session>().WithMany().HasForeignKey(e => e.SourceSessionId).OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasIndex(e => new { e.UserId, e.Id });
        builder.HasIndex(e => e.TargetId);
        builder.HasIndex(e => e.SourceSessionId);
        builder.HasIndex(e => e.TenantId);
    }
}
