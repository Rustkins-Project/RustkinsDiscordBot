using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RustkinsDiscordBot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class D2Questions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AgentQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IdempotencyKey = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestedBy = table.Column<string>(type: "TEXT", nullable: false),
                    RequestHash = table.Column<string>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Question = table.Column<string>(type: "TEXT", nullable: false),
                    Context = table.Column<string>(type: "TEXT", nullable: false),
                    ReferencesJson = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    GuildId = table.Column<long>(type: "INTEGER", nullable: true),
                    ChannelId = table.Column<long>(type: "INTEGER", nullable: true),
                    MessageId = table.Column<long>(type: "INTEGER", nullable: true),
                    ThreadId = table.Column<long>(type: "INTEGER", nullable: true),
                    PublicationState = table.Column<string>(type: "TEXT", nullable: false),
                    PublicationAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    NextPublicationAttemptAt = table.Column<DateTimeOffset>(
                        type: "TEXT",
                        nullable: false
                    ),
                    PublicationError = table.Column<string>(type: "TEXT", nullable: true),
                    AnswerNoticeState = table.Column<string>(type: "TEXT", nullable: false),
                    AnswerNoticeAttempts = table.Column<int>(type: "INTEGER", nullable: false),
                    NextAnswerNoticeAttemptAt = table.Column<DateTimeOffset>(
                        type: "TEXT",
                        nullable: false
                    ),
                    AnswerNoticeError = table.Column<string>(type: "TEXT", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentQuestions", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "QuestionAnswers",
                columns: table => new
                {
                    QuestionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<long>(type: "INTEGER", nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false),
                    AnsweredByDiscordId = table.Column<long>(type: "INTEGER", nullable: false),
                    ValidatedByDiscordId = table.Column<long>(type: "INTEGER", nullable: false),
                    ValidatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionAnswers", x => x.QuestionId);
                    table.ForeignKey(
                        name: "FK_QuestionAnswers_AgentQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "AgentQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AgentQuestions_RequestedBy_IdempotencyKey",
                table: "AgentQuestions",
                columns: new[] { "RequestedBy", "IdempotencyKey" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_AgentQuestions_ThreadId",
                table: "AgentQuestions",
                column: "ThreadId",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "QuestionAnswers");

            migrationBuilder.DropTable(name: "AgentQuestions");
        }
    }
}
