using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recall.Server.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AddLifeDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "life_details",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    tenant_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    user_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    last_modified_on = table.Column<string>(type: "TEXT", nullable: true),
                    is_deleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    version = table.Column<uint>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_life_details", x => x.id);
                    table.ForeignKey(
                        name: "fk_life_details_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_life_details_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "life_detail_proposals",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    tenant_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    user_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "BINARY"),
                    kind = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    target_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true, collation: "BINARY"),
                    text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    source_session_id = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true, collation: "BINARY"),
                    last_modified_on = table.Column<string>(type: "TEXT", nullable: true),
                    is_deleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    version = table.Column<uint>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_life_detail_proposals", x => x.id);
                    table.ForeignKey(
                        name: "fk_life_detail_proposals_life_details_target_id",
                        column: x => x.target_id,
                        principalTable: "life_details",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_life_detail_proposals_sessions_source_session_id",
                        column: x => x.source_session_id,
                        principalTable: "sessions",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_life_detail_proposals_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_life_detail_proposals_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_life_detail_proposals_source_session_id",
                table: "life_detail_proposals",
                column: "source_session_id");

            migrationBuilder.CreateIndex(
                name: "ix_life_detail_proposals_target_id",
                table: "life_detail_proposals",
                column: "target_id");

            migrationBuilder.CreateIndex(
                name: "ix_life_detail_proposals_tenant_id",
                table: "life_detail_proposals",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_life_detail_proposals_user_id_id",
                table: "life_detail_proposals",
                columns: new[] { "user_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_life_details_tenant_id",
                table: "life_details",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_life_details_user_id_id",
                table: "life_details",
                columns: new[] { "user_id", "id" });

            // LD-20 adds the Sync feed later, so these tables get the guard of a deleted owner and no sync triggers.
            migrationBuilder.AddOwnerGuard("life_details");
            migrationBuilder.AddOwnerGuard("life_detail_proposals");
            migrationBuilder.AddOwnerPurgeWithLifeDetails();
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddOwnerPurgeWithImports();

            migrationBuilder.DropTable(
                name: "life_detail_proposals");

            migrationBuilder.DropTable(
                name: "life_details");
        }
    }
}
