using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ArmStates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "arm_states",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arm_states", x => x.group_id);
                    table.CheckConstraint("ck_arm_states_group", "(site_id IS NULL AND group_id = '00000000-0000-0000-0000-000000000000') OR (site_id IS NOT NULL AND site_id = group_id)");
                    table.CheckConstraint("ck_arm_states_revision", "revision >= 1");
                    table.CheckConstraint("ck_arm_states_state", "state IN ('armed', 'disarmed')");
                    table.ForeignKey(
                        name: "fk_arm_states_sites",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_arm_states_site_id",
                table: "arm_states",
                column: "site_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "arm_states");
        }
    }
}
