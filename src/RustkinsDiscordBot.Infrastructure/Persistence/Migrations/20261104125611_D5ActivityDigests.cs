using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class D5ActivityDigests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ActivityDigests",
                columns: table => new
                {
                    ReportDate = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ActivityDigests", x => x.ReportDate);
                }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ActivityDigests");
        }
    }
}
