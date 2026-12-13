namespace Recall.Server.Databases.EntityConfigurations;

using Domain.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public sealed class SyncEpochConfiguration : IEntityTypeConfiguration<SyncEpoch>
{
    public void Configure(EntityTypeBuilder<SyncEpoch> builder)
    {
        builder.HasKey(e => e.Number);
        builder.Property(e => e.Number).ValueGeneratedOnAdd().HasAnnotation("Sqlite:Autoincrement", true);
        builder.Property(e => e.Token).IsRequired().HasMaxLength(SyncEpoch.TokenLength);
        builder.HasIndex(e => e.Token);
    }
}
