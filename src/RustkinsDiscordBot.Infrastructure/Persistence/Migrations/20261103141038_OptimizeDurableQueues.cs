using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OptimizeDurableQueues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ConvertTextDeadlineToEpoch(migrationBuilder, "PullRequestReminders", "NextAttemptAt");
            ConvertTextDeadlineToEpoch(
                migrationBuilder,
                "InfrastructureNotifications",
                "NextAttemptAt"
            );
            ConvertTextDeadlineToEpoch(migrationBuilder, "GitHubDeliveries", "NextAttemptAt");
            ConvertTextDeadlineToEpoch(migrationBuilder, "CiWorkflowDeliveries", "NextAttemptAt");
            ConvertTextDeadlineToEpoch(migrationBuilder, "CiNotifications", "NextAttemptAt");
            ConvertTextDeadlineToEpoch(
                migrationBuilder,
                "AgentQuestions",
                "NextPublicationAttemptAt"
            );
            ConvertTextDeadlineToEpoch(
                migrationBuilder,
                "AgentQuestions",
                "NextAnswerNoticeAttemptAt"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAttemptAt",
                table: "PullRequestReminders",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAttemptAt",
                table: "InfrastructureNotifications",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAttemptAt",
                table: "GitHubDeliveries",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAttemptAt",
                table: "CiWorkflowDeliveries",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAttemptAt",
                table: "CiNotifications",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextPublicationAttemptAt",
                table: "AgentQuestions",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "NextAnswerNoticeAttemptAt",
                table: "AgentQuestions",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.CreateIndex(
                name: "IX_PullRequestReminders_State_NextAttemptAt",
                table: "PullRequestReminders",
                columns: new[] { "State", "NextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_InfrastructureNotifications_State_NextAttemptAt",
                table: "InfrastructureNotifications",
                columns: new[] { "State", "NextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_GitHubDeliveries_State_NextAttemptAt",
                table: "GitHubDeliveries",
                columns: new[] { "State", "NextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CiWorkflowDeliveries_State_NextAttemptAt",
                table: "CiWorkflowDeliveries",
                columns: new[] { "State", "NextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CiNotifications_State_NextAttemptAt",
                table: "CiNotifications",
                columns: new[] { "State", "NextAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AgentQuestions_AnswerNoticeState_NextAnswerNoticeAttemptAt",
                table: "AgentQuestions",
                columns: new[] { "AnswerNoticeState", "NextAnswerNoticeAttemptAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AgentQuestions_PublicationState_NextPublicationAttemptAt",
                table: "AgentQuestions",
                columns: new[] { "PublicationState", "NextPublicationAttemptAt" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PullRequestReminders_State_NextAttemptAt",
                table: "PullRequestReminders"
            );

            migrationBuilder.DropIndex(
                name: "IX_InfrastructureNotifications_State_NextAttemptAt",
                table: "InfrastructureNotifications"
            );

            migrationBuilder.DropIndex(
                name: "IX_GitHubDeliveries_State_NextAttemptAt",
                table: "GitHubDeliveries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CiWorkflowDeliveries_State_NextAttemptAt",
                table: "CiWorkflowDeliveries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CiNotifications_State_NextAttemptAt",
                table: "CiNotifications"
            );

            migrationBuilder.DropIndex(
                name: "IX_AgentQuestions_AnswerNoticeState_NextAnswerNoticeAttemptAt",
                table: "AgentQuestions"
            );

            migrationBuilder.DropIndex(
                name: "IX_AgentQuestions_PublicationState_NextPublicationAttemptAt",
                table: "AgentQuestions"
            );

            ConvertEpochDeadlineToText(migrationBuilder, "PullRequestReminders", "NextAttemptAt");
            ConvertEpochDeadlineToText(
                migrationBuilder,
                "InfrastructureNotifications",
                "NextAttemptAt"
            );
            ConvertEpochDeadlineToText(migrationBuilder, "GitHubDeliveries", "NextAttemptAt");
            ConvertEpochDeadlineToText(migrationBuilder, "CiWorkflowDeliveries", "NextAttemptAt");
            ConvertEpochDeadlineToText(migrationBuilder, "CiNotifications", "NextAttemptAt");
            ConvertEpochDeadlineToText(
                migrationBuilder,
                "AgentQuestions",
                "NextPublicationAttemptAt"
            );
            ConvertEpochDeadlineToText(
                migrationBuilder,
                "AgentQuestions",
                "NextAnswerNoticeAttemptAt"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "PullRequestReminders",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "InfrastructureNotifications",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "GitHubDeliveries",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "CiWorkflowDeliveries",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "CiNotifications",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextPublicationAttemptAt",
                table: "AgentQuestions",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "NextAnswerNoticeAttemptAt",
                table: "AgentQuestions",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );
        }

        private static void ConvertTextDeadlineToEpoch(
            MigrationBuilder migrationBuilder,
            string table,
            string column
        ) =>
            migrationBuilder.Sql(
                $"UPDATE \"{table}\" SET \"{column}\" = unixepoch(\"{column}\") * 1000 WHERE typeof(\"{column}\") = 'text';"
            );

        private static void ConvertEpochDeadlineToText(
            MigrationBuilder migrationBuilder,
            string table,
            string column
        ) =>
            migrationBuilder.Sql(
                $"UPDATE \"{table}\" SET \"{column}\" = strftime('%Y-%m-%d %H:%M:%f+00:00', \"{column}\" / 1000.0, 'unixepoch') WHERE typeof(\"{column}\") = 'integer';"
            );
    }
}
