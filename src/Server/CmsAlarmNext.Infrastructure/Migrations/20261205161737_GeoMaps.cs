using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GeoMaps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_maps_kind",
                table: "maps");

            migrationBuilder.AddColumn<double>(
                name: "geo_lat",
                table: "maps",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "geo_lon",
                table: "maps",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "geo_max_zoom",
                table: "maps",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "geo_zoom",
                table: "maps",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "map_settings",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    tile_base_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_map_settings", x => x.id);
                    table.CheckConstraint("ck_map_settings_revision", "revision >= 1");
                    table.CheckConstraint("ck_map_settings_single", "id = 1");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_maps_geo",
                table: "maps",
                sql: "(kind = 'floor' AND geo_lat IS NULL AND geo_lon IS NULL AND geo_zoom IS NULL AND geo_max_zoom IS NULL) OR (kind = 'geo' AND image_id IS NULL AND geo_lat IS NOT NULL AND geo_lon IS NOT NULL AND geo_zoom IS NOT NULL AND geo_max_zoom IS NOT NULL AND geo_lat BETWEEN -85.0511287798066 AND 85.0511287798066 AND geo_lon BETWEEN -180 AND 180 AND geo_max_zoom BETWEEN 2 AND 20 AND geo_zoom BETWEEN 2 AND geo_max_zoom)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_maps_kind",
                table: "maps",
                sql: "kind IN ('floor', 'geo')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // MẤT DỮ LIỆU GIS: mặt bằng con của bản đồ GIS về gốc (trùng tên ở gốc thì lệnh dừng, cả giao dịch huỷ, không xoá gì), rồi xoá bản đồ GIS từ lá lên
            // (khoá ngoại cha là RESTRICT) — mục và liên kết trỏ tới mất theo (CASCADE)
            migrationBuilder.Sql("UPDATE maps SET parent_id = NULL WHERE parent_id IN (SELECT id FROM maps WHERE kind = 'geo') AND kind = 'floor';");
            migrationBuilder.Sql(
                "DO $$ BEGIN LOOP DELETE FROM maps m WHERE m.kind = 'geo' AND NOT EXISTS (SELECT 1 FROM maps c WHERE c.parent_id = m.id); "
                + "EXIT WHEN NOT FOUND; END LOOP; END $$;");

            migrationBuilder.DropTable(
                name: "map_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_maps_geo",
                table: "maps");

            migrationBuilder.DropCheckConstraint(
                name: "ck_maps_kind",
                table: "maps");

            migrationBuilder.DropColumn(
                name: "geo_lat",
                table: "maps");

            migrationBuilder.DropColumn(
                name: "geo_lon",
                table: "maps");

            migrationBuilder.DropColumn(
                name: "geo_max_zoom",
                table: "maps");

            migrationBuilder.DropColumn(
                name: "geo_zoom",
                table: "maps");

            migrationBuilder.AddCheckConstraint(
                name: "ck_maps_kind",
                table: "maps",
                sql: "kind = 'floor'");
        }
    }
}
