using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class D6ActivitySummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SummaryJson",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SummaryPublishedAt",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "SummaryJson", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryPublishedAt", table: "ActivityDigests");
        }
    }
}
