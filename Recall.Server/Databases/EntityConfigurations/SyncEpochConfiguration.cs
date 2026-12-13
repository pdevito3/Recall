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
        // Each pull and each settings save looks the token up. Only the start of the server writes a row, so no request gets the
        // error of this index. Two random tokens that match make that one start fail, and the next start draws again.
        builder.HasIndex(e => e.Token).IsUnique().ForStaleVersion();
    }
}
