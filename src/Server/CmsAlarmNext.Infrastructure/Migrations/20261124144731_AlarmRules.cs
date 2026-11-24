using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CmsAlarmNext.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlarmRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alarm_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_normalized = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    channel_index = table.Column<int>(type: "integer", nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    arm_condition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rearm_seconds = table.Column<int>(type: "integer", nullable: false),
                    active_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    active_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    flash_map = table.Column<bool>(type: "boolean", nullable: false),
                    play_sound = table.Column<bool>(type: "boolean", nullable: false),
                    preset = table.Column<int>(type: "integer", nullable: true),
                    tour = table.Column<int>(type: "integer", nullable: true),
                    output_min_seconds = table.Column<int>(type: "integer", nullable: false),
                    keep_output_until_normal = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alarm_rules", x => x.id);
                    table.CheckConstraint("ck_alarm_rules_active", "(active_from IS NULL AND active_to IS NULL) OR (active_from IS NOT NULL AND active_to IS NOT NULL AND active_from <> active_to)");
                    table.CheckConstraint("ck_alarm_rules_arm_condition", "arm_condition IN ('when_armed', 'always')");
                    table.CheckConstraint("ck_alarm_rules_kind", "kind = 'DI'");
                    table.CheckConstraint("ck_alarm_rules_output_time", "output_min_seconds BETWEEN 30 AND 86400");
                    table.CheckConstraint("ck_alarm_rules_preset", "preset IS NULL OR preset BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_alarm_rules_priority", "priority BETWEEN 0 AND 4");
                    table.CheckConstraint("ck_alarm_rules_rearm", "rearm_seconds BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_alarm_rules_tour", "tour IS NULL OR tour BETWEEN 1 AND 8");
                    table.ForeignKey(
                        name: "fk_alarm_rules_device_channels",
                        columns: x => new { x.device_id, x.kind, x.channel_index },
                        principalTable: "device_channels",
                        principalColumns: new[] { "device_id", "kind", "channel_index" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "contacts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    phone = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    zalo_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    deleted = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contacts", x => x.id);
                    table.CheckConstraint("ck_contacts_address", "phone <> '' OR email <> '' OR zalo_id <> ''");
                });

            migrationBuilder.CreateTable(
                name: "alarm_rule_cameras",
                columns: table => new
                {
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    camera_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alarm_rule_cameras", x => new { x.rule_id, x.camera_id });
                    table.ForeignKey(
                        name: "fk_alarm_rule_cameras_alarm_rules",
                        column: x => x.rule_id,
                        principalTable: "alarm_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alarm_rule_cameras_cameras",
                        column: x => x.camera_id,
                        principalTable: "cameras",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "alarm_rule_outputs",
                columns: table => new
                {
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    channel_index = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alarm_rule_outputs", x => new { x.rule_id, x.device_id, x.kind, x.channel_index });
                    table.CheckConstraint("ck_alarm_rule_outputs_kind", "kind = 'DO'");
                    table.ForeignKey(
                        name: "fk_alarm_rule_outputs_alarm_rules",
                        column: x => x.rule_id,
                        principalTable: "alarm_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alarm_rule_outputs_device_channels",
                        columns: x => new { x.device_id, x.kind, x.channel_index },
                        principalTable: "device_channels",
                        principalColumns: new[] { "device_id", "kind", "channel_index" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "alarm_rule_recipients",
                columns: table => new
                {
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<bool>(type: "boolean", nullable: false),
                    sms = table.Column<bool>(type: "boolean", nullable: false),
                    zalo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alarm_rule_recipients", x => new { x.rule_id, x.contact_id });
                    table.CheckConstraint("ck_alarm_rule_recipients_channel", "email OR sms OR zalo");
                    table.ForeignKey(
                        name: "fk_alarm_rule_recipients_alarm_rules",
                        column: x => x.rule_id,
                        principalTable: "alarm_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alarm_rule_recipients_contacts",
                        column: x => x.contact_id,
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alarm_rule_cameras_camera_id",
                table: "alarm_rule_cameras",
                column: "camera_id");

            migrationBuilder.CreateIndex(
                name: "ix_alarm_rule_outputs_channel",
                table: "alarm_rule_outputs",
                columns: new[] { "device_id", "kind", "channel_index" });

            migrationBuilder.CreateIndex(
                name: "ix_alarm_rule_recipients_contact_id",
                table: "alarm_rule_recipients",
                column: "contact_id");

            migrationBuilder.CreateIndex(
                name: "ix_alarm_rules_input",
                table: "alarm_rules",
                columns: new[] { "device_id", "kind", "channel_index" });

            migrationBuilder.CreateIndex(
                name: "ux_alarm_rules_name",
                table: "alarm_rules",
                column: "name_normalized",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alarm_rule_cameras");

            migrationBuilder.DropTable(
                name: "alarm_rule_outputs");

            migrationBuilder.DropTable(
                name: "alarm_rule_recipients");

            migrationBuilder.DropTable(
                name: "alarm_rules");

            migrationBuilder.DropTable(
                name: "contacts");
        }
    }
}
