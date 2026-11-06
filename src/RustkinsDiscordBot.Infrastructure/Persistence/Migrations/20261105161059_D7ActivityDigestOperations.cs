using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class D7ActivityDigestOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PublicationAttempts",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<string>(
                name: "PublicationError",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "PublicationLastAttemptedAt",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "PublicationNextAttemptAt",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "PublicationState",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: false,
                defaultValue: "pending"
            );

            migrationBuilder.AddColumn<int>(
                name: "SummaryAttempts",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<string>(
                name: "SummaryError",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "SummaryLastAttemptedAt",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "SummaryNextAttemptAt",
                table: "ActivityDigests",
                type: "INTEGER",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "SummaryState",
                table: "ActivityDigests",
                type: "TEXT",
                nullable: false,
                defaultValue: "none"
            );

            migrationBuilder.Sql(
                """
                UPDATE ActivityDigests
                SET PublicationState = CASE
                        WHEN PublishedAt IS NULL THEN 'pending'
                        ELSE 'completed'
                    END,
                    SummaryState = CASE
                        WHEN SummaryPublishedAt IS NOT NULL THEN 'completed'
                        WHEN SummaryJson IS NOT NULL THEN 'pending'
                        ELSE 'none'
                    END;
                """
            );

            migrationBuilder.CreateIndex(
                name: "IX_ActivityDigests_PublicationState_PublicationNextAttemptAt",
                table: "ActivityDigests",
                columns: new[] { "PublicationState", "PublicationNextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_ActivityDigests_SummaryState_SummaryNextAttemptAt",
                table: "ActivityDigests",
                columns: new[] { "SummaryState", "SummaryNextAttemptAt" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ActivityDigests_PublicationState_PublicationNextAttemptAt",
                table: "ActivityDigests"
            );

            migrationBuilder.DropIndex(
                name: "IX_ActivityDigests_SummaryState_SummaryNextAttemptAt",
                table: "ActivityDigests"
            );

            migrationBuilder.DropColumn(name: "PublicationAttempts", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "PublicationError", table: "ActivityDigests");

            migrationBuilder.DropColumn(
                name: "PublicationLastAttemptedAt",
                table: "ActivityDigests"
            );

            migrationBuilder.DropColumn(name: "PublicationNextAttemptAt", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "PublicationState", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryAttempts", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryError", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryLastAttemptedAt", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryNextAttemptAt", table: "ActivityDigests");

            migrationBuilder.DropColumn(name: "SummaryState", table: "ActivityDigests");
        }
    }
}
