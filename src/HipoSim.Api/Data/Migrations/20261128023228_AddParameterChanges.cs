using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HipoSim.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddParameterChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "parameter_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    parameter_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    previous_value = table.Column<string>(type: "jsonb", nullable: true),
                    new_value = table.Column<string>(type: "jsonb", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parameter_changes", x => x.id);
                    table.ForeignKey(
                        name: "FK_parameter_changes_users_changed_by",
                        column: x => x.changed_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_parameter_changes_changed_at",
                table: "parameter_changes",
                column: "changed_at");

            migrationBuilder.CreateIndex(
                name: "IX_parameter_changes_changed_by",
                table: "parameter_changes",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "ix_parameter_changes_key_changed_at",
                table: "parameter_changes",
                columns: new[] { "parameter_key", "changed_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "parameter_changes");
        }
    }
}
