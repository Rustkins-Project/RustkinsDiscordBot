using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OptimizeRetentionPurges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "TrackedPullRequests" SET "ClosedAt" = CAST(strftime('%s', "ClosedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "ClosedAt"), 4, 3) AS INTEGER) WHERE "ClosedAt" IS NOT NULL AND typeof("ClosedAt") = 'text';
                UPDATE "QuestionAnswers" SET "ValidatedAt" = CAST(strftime('%s', "ValidatedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "ValidatedAt"), 4, 3) AS INTEGER) WHERE typeof("ValidatedAt") = 'text';
                UPDATE "InfrastructureNotifications" SET "CreatedAt" = CAST(strftime('%s', "CreatedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "CreatedAt"), 4, 3) AS INTEGER) WHERE typeof("CreatedAt") = 'text';
                UPDATE "GitHubDeliveries" SET "ReceivedAt" = CAST(strftime('%s', "ReceivedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "ReceivedAt"), 4, 3) AS INTEGER) WHERE typeof("ReceivedAt") = 'text';
                UPDATE "CiWorkflowDeliveries" SET "ReceivedAt" = CAST(strftime('%s', "ReceivedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "ReceivedAt"), 4, 3) AS INTEGER) WHERE typeof("ReceivedAt") = 'text';
                UPDATE "CiNotifications" SET "CreatedAt" = CAST(strftime('%s', "CreatedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "CreatedAt"), 4, 3) AS INTEGER) WHERE typeof("CreatedAt") = 'text';
                UPDATE "AuditEvents" SET "OccurredAt" = CAST(strftime('%s', "OccurredAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "OccurredAt"), 4, 3) AS INTEGER) WHERE typeof("OccurredAt") = 'text';
                UPDATE "AgentQuestions" SET "CreatedAt" = CAST(strftime('%s', "CreatedAt") AS INTEGER) * 1000 + CAST(substr(strftime('%f', "CreatedAt"), 4, 3) AS INTEGER) WHERE typeof("CreatedAt") = 'text';
                """
            );

            migrationBuilder.AlterColumn<long>(
                name: "ClosedAt",
                table: "TrackedPullRequests",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<long>(
                name: "ValidatedAt",
                table: "QuestionAnswers",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "CreatedAt",
                table: "InfrastructureNotifications",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "ReceivedAt",
                table: "GitHubDeliveries",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "ReceivedAt",
                table: "CiWorkflowDeliveries",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "CreatedAt",
                table: "CiNotifications",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "OccurredAt",
                table: "AuditEvents",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.AlterColumn<long>(
                name: "CreatedAt",
                table: "AgentQuestions",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "TEXT"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedPullRequests_State_ClosedAt",
                table: "TrackedPullRequests",
                columns: new[] { "State", "ClosedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_QuestionAnswers_ValidatedAt",
                table: "QuestionAnswers",
                column: "ValidatedAt"
            );

            migrationBuilder.CreateIndex(
                name: "IX_InfrastructureNotifications_State_CreatedAt",
                table: "InfrastructureNotifications",
                columns: new[] { "State", "CreatedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_GitHubDeliveries_ReceivedAt",
                table: "GitHubDeliveries",
                column: "ReceivedAt"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CiWorkflowDeliveries_ReceivedAt",
                table: "CiWorkflowDeliveries",
                column: "ReceivedAt"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CiNotifications_State_CreatedAt",
                table: "CiNotifications",
                columns: new[] { "State", "CreatedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_OccurredAt",
                table: "AuditEvents",
                column: "OccurredAt"
            );

            migrationBuilder.CreateIndex(
                name: "IX_AgentQuestions_PublicationState_AnswerNoticeState_CreatedAt",
                table: "AgentQuestions",
                columns: new[] { "PublicationState", "AnswerNoticeState", "CreatedAt" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedPullRequests_State_ClosedAt",
                table: "TrackedPullRequests"
            );

            migrationBuilder.DropIndex(
                name: "IX_QuestionAnswers_ValidatedAt",
                table: "QuestionAnswers"
            );

            migrationBuilder.DropIndex(
                name: "IX_InfrastructureNotifications_State_CreatedAt",
                table: "InfrastructureNotifications"
            );

            migrationBuilder.DropIndex(
                name: "IX_GitHubDeliveries_ReceivedAt",
                table: "GitHubDeliveries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CiWorkflowDeliveries_ReceivedAt",
                table: "CiWorkflowDeliveries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CiNotifications_State_CreatedAt",
                table: "CiNotifications"
            );

            migrationBuilder.DropIndex(name: "IX_AuditEvents_OccurredAt", table: "AuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_AgentQuestions_PublicationState_AnswerNoticeState_CreatedAt",
                table: "AgentQuestions"
            );

            migrationBuilder.Sql(
                """
                UPDATE "TrackedPullRequests" SET "ClosedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "ClosedAt" / 1000.0, 'unixepoch') WHERE "ClosedAt" IS NOT NULL AND typeof("ClosedAt") = 'integer';
                UPDATE "QuestionAnswers" SET "ValidatedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "ValidatedAt" / 1000.0, 'unixepoch') WHERE typeof("ValidatedAt") = 'integer';
                UPDATE "InfrastructureNotifications" SET "CreatedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "CreatedAt" / 1000.0, 'unixepoch') WHERE typeof("CreatedAt") = 'integer';
                UPDATE "GitHubDeliveries" SET "ReceivedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "ReceivedAt" / 1000.0, 'unixepoch') WHERE typeof("ReceivedAt") = 'integer';
                UPDATE "CiWorkflowDeliveries" SET "ReceivedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "ReceivedAt" / 1000.0, 'unixepoch') WHERE typeof("ReceivedAt") = 'integer';
                UPDATE "CiNotifications" SET "CreatedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "CreatedAt" / 1000.0, 'unixepoch') WHERE typeof("CreatedAt") = 'integer';
                UPDATE "AuditEvents" SET "OccurredAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "OccurredAt" / 1000.0, 'unixepoch') WHERE typeof("OccurredAt") = 'integer';
                UPDATE "AgentQuestions" SET "CreatedAt" = strftime('%Y-%m-%dT%H:%M:%f+00:00', "CreatedAt" / 1000.0, 'unixepoch') WHERE typeof("CreatedAt") = 'integer';
                """
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "TrackedPullRequests",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "INTEGER",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ValidatedAt",
                table: "QuestionAnswers",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "InfrastructureNotifications",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ReceivedAt",
                table: "GitHubDeliveries",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ReceivedAt",
                table: "CiWorkflowDeliveries",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "CiNotifications",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "OccurredAt",
                table: "AuditEvents",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "AgentQuestions",
                type: "TEXT",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER"
            );
        }
    }
}
