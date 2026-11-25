using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Maps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "map_icons",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_map_icons", x => x.id);
                    table.CheckConstraint("ck_map_icons_length", "octet_length(data) BETWEEN 1 AND 131072");
                });

            migrationBuilder.CreateTable(
                name: "map_images",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    byte_length = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_map_images", x => x.id);
                    table.CheckConstraint("ck_map_images_format", "format IN ('png', 'jpeg', 'bmp')");
                    table.CheckConstraint("ck_map_images_length", "byte_length BETWEEN 1 AND 20971520 AND byte_length = octet_length(data)");
                    table.CheckConstraint("ck_map_images_size", "width > 0 AND height > 0 AND width::bigint * height <= 40000000");
                });

            migrationBuilder.CreateTable(
                name: "maps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_normalized = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    image_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maps", x => x.id);
                    table.CheckConstraint("ck_maps_kind", "kind = 'floor'");
                    table.CheckConstraint("ck_maps_parent", "parent_id IS NULL OR parent_id <> id");
                    table.CheckConstraint("ck_maps_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_maps_map_images",
                        column: x => x.image_id,
                        principalTable: "map_images",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_maps_parent",
                        column: x => x.parent_id,
                        principalTable: "maps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_maps_sites",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    map_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: true),
                    channel_index = table.Column<int>(type: "integer", nullable: true),
                    camera_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_map_id = table.Column<Guid>(type: "uuid", nullable: true),
                    x = table.Column<double>(type: "double precision", nullable: false),
                    y = table.Column<double>(type: "double precision", nullable: false),
                    builtin_icon = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    icon_id = table.Column<Guid>(type: "uuid", nullable: true),
                    icon_size = table.Column<int>(type: "integer", nullable: false),
                    label_hidden = table.Column<bool>(type: "boolean", nullable: false),
                    label_font_size = table.Column<double>(type: "double precision", nullable: false),
                    label_dx = table.Column<double>(type: "double precision", nullable: true),
                    label_dy = table.Column<double>(type: "double precision", nullable: true),
                    fence_points = table.Column<double[]>(type: "double precision[]", nullable: true),
                    fence_width = table.Column<int>(type: "integer", nullable: true),
                    fence_label_dx = table.Column<double>(type: "double precision", nullable: true),
                    fence_label_dy = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_map_items", x => x.id);
                    table.CheckConstraint("ck_map_items_fence", "(fence_points IS NULL AND fence_width IS NULL AND fence_label_dx IS NULL AND fence_label_dy IS NULL) OR (kind = 'DI' AND fence_points IS NOT NULL AND fence_width IS NOT NULL AND fence_width BETWEEN 2 AND 12 AND cardinality(fence_points) BETWEEN 4 AND 400 AND cardinality(fence_points) % 2 = 0 AND array_position(fence_points, NULL) IS NULL AND 0 <= ALL (fence_points) AND 1 >= ALL (fence_points))");
                    table.CheckConstraint("ck_map_items_fence_label", "(fence_label_dx IS NULL AND fence_label_dy IS NULL) OR (fence_label_dx IS NOT NULL AND fence_label_dy IS NOT NULL AND fence_label_dx BETWEEN -1 AND 1 AND fence_label_dy BETWEEN -1 AND 1)");
                    table.CheckConstraint("ck_map_items_icon", "builtin_icon IS NULL OR icon_id IS NULL");
                    table.CheckConstraint("ck_map_items_icon_size", "icon_size BETWEEN 12 AND 96");
                    table.CheckConstraint("ck_map_items_label_font", "label_font_size BETWEEN 5 AND 24");
                    table.CheckConstraint("ck_map_items_label_offset", "(label_dx IS NULL AND label_dy IS NULL) OR (label_dx IS NOT NULL AND label_dy IS NOT NULL AND label_dx BETWEEN -1 AND 1 AND label_dy BETWEEN -1 AND 1)");
                    table.CheckConstraint("ck_map_items_object", "(kind IN ('DI', 'DO') AND device_id IS NOT NULL AND channel_index IS NOT NULL AND camera_id IS NULL AND target_map_id IS NULL) OR (kind = 'CAM' AND camera_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND target_map_id IS NULL) OR (kind = 'MAP' AND target_map_id IS NOT NULL AND target_map_id <> map_id AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL)");
                    table.CheckConstraint("ck_map_items_position", "x BETWEEN 0 AND 1 AND y BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_map_items_cameras",
                        column: x => x.camera_id,
                        principalTable: "cameras",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_map_items_device_channels",
                        columns: x => new { x.device_id, x.kind, x.channel_index },
                        principalTable: "device_channels",
                        principalColumns: new[] { "device_id", "kind", "channel_index" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_map_items_map_icons",
                        column: x => x.icon_id,
                        principalTable: "map_icons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_map_items_maps",
                        column: x => x.map_id,
                        principalTable: "maps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_map_items_target_maps",
                        column: x => x.target_map_id,
                        principalTable: "maps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_map_items_camera_id",
                table: "map_items",
                column: "camera_id");

            migrationBuilder.CreateIndex(
                name: "ix_map_items_channel",
                table: "map_items",
                columns: new[] { "device_id", "kind", "channel_index" });

            migrationBuilder.CreateIndex(
                name: "ix_map_items_icon_id",
                table: "map_items",
                column: "icon_id");

            migrationBuilder.CreateIndex(
                name: "ix_map_items_target_map_id",
                table: "map_items",
                column: "target_map_id");

            migrationBuilder.CreateIndex(
                name: "ux_map_items_object",
                table: "map_items",
                columns: new[] { "map_id", "kind", "device_id", "channel_index", "camera_id", "target_map_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_maps_parent_id",
                table: "maps",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ux_maps_image_id",
                table: "maps",
                column: "image_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_maps_name",
                table: "maps",
                columns: new[] { "site_id", "parent_id", "name_normalized" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "map_items");

            migrationBuilder.DropTable(
                name: "map_icons");

            migrationBuilder.DropTable(
                name: "maps");

            migrationBuilder.DropTable(
                name: "map_images");
        }
    }
}
