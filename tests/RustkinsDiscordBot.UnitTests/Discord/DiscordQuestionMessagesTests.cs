using System.Text;
using RustkinsDiscordBot.Api.Questions;
using RustkinsDiscordBot.Domain.Questions;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DiscordQuestionMessagesTests
{
    [Fact]
    public void LongQuestion_IsPublishedLosslesslyInBoundedThreadParts()
    {
        var question = CreateQuestion(
            new string('Q', 3990) + " 🦀 fin",
            new string('C', 1990) + " fin"
        );

        var parts = DiscordQuestionMessages.FormatThreadParts(question);
        Assert.True(parts.Count > 1);
        var content = new StringBuilder();
        var strictUtf16 = new UnicodeEncoding(false, false, true);
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            Assert.True(part.Length <= 2000);
            _ = strictUtf16.GetBytes(part);
            var marker = $"\n[rustkins-question-part:{question.Id:N}:{index}]";
            Assert.EndsWith(marker, part);
            content.Append(part[(part.IndexOf('\n') + 1)..^marker.Length]);
        }
        Assert.Equal(DiscordQuestionMessages.FormatFullQuestion(question), content.ToString());
        Assert.Contains("https://github.com/Rustkins/bot/pull/7", content.ToString());
    }

    [Fact]
    public void ShortQuestion_DoesNotAddThreadParts()
    {
        Assert.Empty(
            DiscordQuestionMessages.FormatThreadParts(CreateQuestion("Question ?", "Contexte"))
        );
    }

    private static TeamQuestion CreateQuestion(string text, string context) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "alice",
            "hash",
            "Titre",
            text,
            context,
            [new QuestionReference("PR", "https://github.com/Rustkins/bot/pull/7")],
            QuestionStatus.Pending,
            DateTimeOffset.UtcNow,
            null,
            null,
            null,
            null,
            null
        );
}
