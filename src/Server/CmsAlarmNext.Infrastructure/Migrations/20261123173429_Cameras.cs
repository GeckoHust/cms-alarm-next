using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Cameras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vms_servers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    api_port = table.Column<int>(type: "integer", nullable: false),
                    username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    password_protected = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    deleted = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vms_servers", x => x.id);
                    table.CheckConstraint("ck_vms_servers_api_port", "api_port BETWEEN 1 AND 65535");
                    table.CheckConstraint("ck_vms_servers_password", "password_protected IS NULL OR password_protected ~ '^ENC[0-9]+:'");
                });

            migrationBuilder.CreateTable(
                name: "cameras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    vms_server_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vms_channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    rtsp_port = table.Column<int>(type: "integer", nullable: true),
                    channel = table.Column<int>(type: "integer", nullable: true),
                    main_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    sub_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    password_protected = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    stream_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    deleted = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cameras", x => x.id);
                    table.CheckConstraint("ck_cameras_connection", "CASE type WHEN 'vmspro' THEN vms_server_id IS NOT NULL AND vms_channel_id IS NOT NULL AND host IS NULL AND rtsp_port IS NULL AND channel IS NULL AND main_url IS NULL AND sub_url IS NULL AND password_protected IS NULL WHEN 'custom_rtsp' THEN main_url IS NOT NULL AND vms_server_id IS NULL AND vms_channel_id IS NULL AND host IS NULL AND rtsp_port IS NULL AND channel IS NULL ELSE host IS NOT NULL AND rtsp_port IS NOT NULL AND channel IS NOT NULL AND rtsp_port BETWEEN 1 AND 65535 AND channel >= 1 AND vms_server_id IS NULL AND vms_channel_id IS NULL AND main_url IS NULL AND sub_url IS NULL END");
                    table.CheckConstraint("ck_cameras_password", "password_protected IS NULL OR password_protected ~ '^ENC[0-9]+:'");
                    table.ForeignKey(
                        name: "fk_cameras_sites",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cameras_vms_servers",
                        column: x => x.vms_server_id,
                        principalTable: "vms_servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cameras_site_id",
                table: "cameras",
                column: "site_id");

            migrationBuilder.CreateIndex(
                name: "ix_cameras_vms_server_id",
                table: "cameras",
                column: "vms_server_id");

            migrationBuilder.CreateIndex(
                name: "ux_cameras_stream_key",
                table: "cameras",
                column: "stream_key",
                unique: true,
                filter: "NOT deleted");

            migrationBuilder.CreateIndex(
                name: "ux_vms_servers_endpoint",
                table: "vms_servers",
                columns: new[] { "host", "api_port" },
                unique: true,
                filter: "NOT deleted");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cameras");

            migrationBuilder.DropTable(
                name: "vms_servers");
        }
    }
}
