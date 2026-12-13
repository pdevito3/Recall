using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recall.Server.Databases.Migrations;

/// <inheritdoc />
public partial class _20261213212907_AddOAuthConnectedApps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_client_kind",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_grant",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_last_used_at",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_name",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_refresh_state",
            table: "auth_sessions");

        migrationBuilder.AddColumn<string>(
            name: "client_id",
            table: "auth_sessions",
            type: "TEXT",
            maxLength: 100,
            nullable: true,
            collation: "BINARY");

        migrationBuilder.AddColumn<string>(
            name: "client_id",
            table: "auth_app_codes",
            type: "TEXT",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "grant",
            table: "auth_app_codes",
            type: "TEXT",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "auth_connected_apps",
            columns: table => new
            {
                client_id = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "BINARY"),
                name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                redirect_uris = table.Column<string>(type: "TEXT", maxLength: 5130, nullable: false),
                created_at = table.Column<string>(type: "TEXT", nullable: false),
                version = table.Column<uint>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_auth_connected_apps", x => x.client_id);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_client_id",
            table: "auth_sessions",
            sql: "(client_kind = 'oauth') = (client_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_client_kind",
            table: "auth_sessions",
            sql: "client_kind IN ('web', 'native', 'pat', 'oauth')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_grant",
            table: "auth_sessions",
            sql: "(client_kind IN ('pat', 'oauth')) = (\"grant\" IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_last_used_at",
            table: "auth_sessions",
            sql: "client_kind IN ('pat', 'oauth') OR last_used_at IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_name",
            table: "auth_sessions",
            sql: "(client_kind IN ('pat', 'oauth')) = (name IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_refresh_state",
            table: "auth_sessions",
            sql: "(client_kind IN ('web', 'pat') AND refresh_family_hash IS NULL AND refresh_hash IS NULL) OR (client_kind IN ('native', 'oauth') AND refresh_family_hash IS NOT NULL AND refresh_hash IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_app_codes_client",
            table: "auth_app_codes",
            sql: "(client_id IS NULL) = (\"grant\" IS NULL)");

        migrationBuilder.CreateIndex(
            name: "ix_auth_connected_apps_client_id",
            table: "auth_connected_apps",
            column: "client_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_auth_connected_apps_created_at",
            table: "auth_connected_apps",
            column: "created_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "auth_connected_apps");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_client_id",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_client_kind",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_grant",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_last_used_at",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_name",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_sessions_refresh_state",
            table: "auth_sessions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_app_codes_client",
            table: "auth_app_codes");

        migrationBuilder.DropColumn(
            name: "client_id",
            table: "auth_sessions");

        migrationBuilder.DropColumn(
            name: "client_id",
            table: "auth_app_codes");

        migrationBuilder.DropColumn(
            name: "grant",
            table: "auth_app_codes");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_client_kind",
            table: "auth_sessions",
            sql: "client_kind IN ('web', 'native', 'pat')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_grant",
            table: "auth_sessions",
            sql: "(client_kind = 'pat') = (\"grant\" IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_last_used_at",
            table: "auth_sessions",
            sql: "client_kind = 'pat' OR last_used_at IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_name",
            table: "auth_sessions",
            sql: "(client_kind = 'pat') = (name IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_auth_sessions_refresh_state",
            table: "auth_sessions",
            sql: "(client_kind IN ('web', 'pat') AND refresh_family_hash IS NULL AND refresh_hash IS NULL) OR (client_kind = 'native' AND refresh_family_hash IS NOT NULL AND refresh_hash IS NOT NULL)");
    }
}
