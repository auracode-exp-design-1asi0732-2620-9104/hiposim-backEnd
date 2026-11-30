using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HipoSim.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminParameters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_parameters",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    value = table.Column<string>(type: "jsonb", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_parameters", x => x.key);
                    table.CheckConstraint("ck_admin_parameters_key", "key IN ('annualEffectiveRate', 'goodPayerBonusRanges')");
                });

            // Starting values: the reference TEA agreed by the team (8.85%) and the Bono del Buen Pagador table the
            // engine already used (taken from the Landing Page; not an official Fondo Mivivienda table).
            migrationBuilder.Sql(
                """
                INSERT INTO admin_parameters (key, value, effective_from) VALUES
                ('annualEffectiveRate', '0.0885', now()),
                ('goodPayerBonusRanges', '[
                    {"minPrice": 0, "maxPrice": 200000, "bonus": 26400},
                    {"minPrice": 200000, "maxPrice": 300000, "bonus": 18200},
                    {"minPrice": 300000, "maxPrice": 400000, "bonus": 10000}
                ]', now());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_parameters");
        }
    }
}
