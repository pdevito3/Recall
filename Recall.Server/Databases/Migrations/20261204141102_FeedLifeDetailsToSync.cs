using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recall.Server.Databases.Migrations
{
    /// <inheritdoc />
    public partial class FeedLifeDetailsToSync : Migration
    {
        private static readonly (string Table, string EntityType)[] Fed =
            [("life_details", "LifeDetail"), ("life_detail_proposals", "LifeDetailProposal")];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, entityType) in Fed)
            {
                // The insert trigger of the feed refuses a deleted owner too.
                migrationBuilder.Sql($"DROP TRIGGER {table}_refuse_deleted_owner;");
                migrationBuilder.AddSyncFeed(table, entityType, IdsMadeBy.Server);

                // Each row from before the feed gets a feed row, so a pull from the start gets it.
                migrationBuilder.Sql($"""
                    INSERT INTO sync_changes (user_id, entity_type, entity_id, client_session_id, is_tombstone)
                    SELECT user_id, '{entityType}', id, NULL, 0 FROM {table} ORDER BY id;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A device whose cursor is past the newest row left resets on its next pull, and a Life detail deleted while rolled back leaves no tombstone.
            foreach (var (table, entityType) in Fed)
            {
                migrationBuilder.Sql($"DROP TRIGGER {table}_sync_insert;");
                migrationBuilder.Sql($"DROP TRIGGER {table}_sync_update;");
                migrationBuilder.Sql($"DROP TRIGGER {table}_sync_delete;");

                // The build before this migration cannot read a line of this entity type.
                migrationBuilder.Sql($"DELETE FROM sync_changes WHERE entity_type = '{entityType}';");
                migrationBuilder.AddOwnerGuard(table);
            }
        }
    }
}
