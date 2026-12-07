using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GeoBasemaps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_maps_geo",
                table: "maps");

            migrationBuilder.AddColumn<string>(
                name: "geo_basemap",
                table: "maps",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // VMC-2: bản đồ GIS đã có dùng nền mặc định Google (chủ dự án: không ưu tiên Map Server) — đổi được trong hộp sửa bản đồ
            migrationBuilder.Sql("UPDATE maps SET geo_basemap = 'google_map' WHERE kind = 'geo';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_maps_geo",
                table: "maps",
                sql: "(kind = 'floor' AND geo_lat IS NULL AND geo_lon IS NULL AND geo_zoom IS NULL AND geo_max_zoom IS NULL AND geo_basemap IS NULL) OR (kind = 'geo' AND image_id IS NULL AND geo_lat IS NOT NULL AND geo_lon IS NOT NULL AND geo_zoom IS NOT NULL AND geo_max_zoom IS NOT NULL AND geo_lat BETWEEN -85.0511287798066 AND 85.0511287798066 AND geo_lon BETWEEN -180 AND 180 AND geo_max_zoom BETWEEN 2 AND 20 AND geo_zoom BETWEEN 2 AND geo_max_zoom AND geo_basemap IN ('google_map', 'google_satellite', 'google_hybrid', 'google_terrain', 'osm', 'map_server'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_maps_geo",
                table: "maps");

            migrationBuilder.DropColumn(
                name: "geo_basemap",
                table: "maps");

            migrationBuilder.AddCheckConstraint(
                name: "ck_maps_geo",
                table: "maps",
                sql: "(kind = 'floor' AND geo_lat IS NULL AND geo_lon IS NULL AND geo_zoom IS NULL AND geo_max_zoom IS NULL) OR (kind = 'geo' AND image_id IS NULL AND geo_lat IS NOT NULL AND geo_lon IS NOT NULL AND geo_zoom IS NOT NULL AND geo_max_zoom IS NOT NULL AND geo_lat BETWEEN -85.0511287798066 AND 85.0511287798066 AND geo_lon BETWEEN -180 AND 180 AND geo_max_zoom BETWEEN 2 AND 20 AND geo_zoom BETWEEN 2 AND geo_max_zoom)");
        }
    }
}
