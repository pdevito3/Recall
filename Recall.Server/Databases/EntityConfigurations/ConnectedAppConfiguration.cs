namespace Recall.Server.Databases.EntityConfigurations;

using Domain;
using Domain.ConnectedApps;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public sealed class ConnectedAppConfiguration : IEntityTypeConfiguration<ConnectedApp>
{
    public void Configure(EntityTypeBuilder<ConnectedApp> builder)
    {
        builder.ToTable("auth_connected_apps");
        builder.HasKey(e => e.ClientId);
        builder.Property(e => e.ClientId).ValueGeneratedNever().HasMaxLength(ConnectedApp.ClientIdMaxLength).UseCollation(EntityId.Collation);
        builder.Property(e => e.Name).IsRequired().HasMaxLength(ConnectedApp.NameMaxLength);
        builder.Property(e => e.RedirectUris).IsRequired().HasMaxLength(ConnectedApp.RedirectUrisMaxLength);
        builder.Property(e => e.Version).IsConcurrencyToken();
        builder.Ignore(e => e.RedirectUriList);

        // The handler checks the client ID first. The index on the key gives a repeated ID its message when two adds race.
        builder.HasIndex(e => e.ClientId).IsUnique().ForRequestField(ConnectedApp.ClientIdField, ConnectedApp.ClientIdInUseMessage);
        builder.HasIndex(e => e.CreatedAt);
    }
}
