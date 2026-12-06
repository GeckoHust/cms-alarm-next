using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SiteItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_map_items_object",
                table: "map_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_map_items_object",
                table: "map_items");

            migrationBuilder.AddColumn<Guid>(
                name: "site_id",
                table: "map_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_map_items_site_id",
                table: "map_items",
                column: "site_id");

            migrationBuilder.CreateIndex(
                name: "ux_map_items_object",
                table: "map_items",
                columns: new[] { "map_id", "kind", "device_id", "channel_index", "camera_id", "target_map_id", "site_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_map_items_object",
                table: "map_items",
                sql: "(kind IN ('DI', 'DO') AND device_id IS NOT NULL AND channel_index IS NOT NULL AND camera_id IS NULL AND target_map_id IS NULL AND site_id IS NULL) OR (kind = 'CAM' AND camera_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND target_map_id IS NULL AND site_id IS NULL) OR (kind = 'MAP' AND target_map_id IS NOT NULL AND target_map_id <> map_id AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL AND site_id IS NULL) OR (kind = 'SIT' AND site_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL AND target_map_id IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_map_items_sites",
                table: "map_items",
                column: "site_id",
                principalTable: "sites",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bản cũ không có mục Site: xoá trước khi đặt lại CHECK (mất mục Site trên bản đồ GIS — ghi trong phiếu GIS-04)
            migrationBuilder.Sql("DELETE FROM map_items WHERE kind = 'SIT';");

            migrationBuilder.DropForeignKey(
                name: "fk_map_items_sites",
                table: "map_items");

            migrationBuilder.DropIndex(
                name: "ix_map_items_site_id",
                table: "map_items");

            migrationBuilder.DropIndex(
                name: "ux_map_items_object",
                table: "map_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_map_items_object",
                table: "map_items");

            migrationBuilder.DropColumn(
                name: "site_id",
                table: "map_items");

            migrationBuilder.CreateIndex(
                name: "ux_map_items_object",
                table: "map_items",
                columns: new[] { "map_id", "kind", "device_id", "channel_index", "camera_id", "target_map_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_map_items_object",
                table: "map_items",
                sql: "(kind IN ('DI', 'DO') AND device_id IS NOT NULL AND channel_index IS NOT NULL AND camera_id IS NULL AND target_map_id IS NULL) OR (kind = 'CAM' AND camera_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND target_map_id IS NULL) OR (kind = 'MAP' AND target_map_id IS NOT NULL AND target_map_id <> map_id AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL)");
        }
    }
}
