using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recall.Server.Databases.Migrations;

/// <inheritdoc />
public partial class _20261213201529_AddOAuthConnectedApps : Migration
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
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

        migrationBuilder.DropCheckConstraint(
            name: "ck_auth_app_codes_client",
            table: "auth_app_codes");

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
