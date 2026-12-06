using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CameraViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "direction",
                table: "map_items",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "view_angle",
                table: "map_items",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_map_items_camera_view",
                table: "map_items",
                sql: "(direction IS NULL AND view_angle IS NULL) OR (kind = 'CAM' AND direction IS NOT NULL AND view_angle IS NOT NULL AND direction BETWEEN 0 AND 359 AND view_angle BETWEEN 10 AND 180)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_map_items_camera_view",
                table: "map_items");

            migrationBuilder.DropColumn(
                name: "direction",
                table: "map_items");

            migrationBuilder.DropColumn(
                name: "view_angle",
                table: "map_items");
        }
    }
}
