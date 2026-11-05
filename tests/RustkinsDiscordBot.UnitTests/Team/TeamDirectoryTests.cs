using RustkinsDiscordBot.Application.Team;

namespace RustkinsDiscordBot.UnitTests;

public sealed class TeamDirectoryTests
{
    [Fact]
    public void TeamDirectory_DuplicateLogin_RejectsConfiguration()
    {
        Assert.Throws<ArgumentException>(() =>
            new TeamDirectory([
                new TeamMemberInput(200, "alice"),
                new TeamMemberInput(201, "bob"),
                new TeamMemberInput(202, "ALICE"),
            ])
        );
    }

    [Fact]
    public void TeamDirectory_ConfiguredMember_MapsLoginAndAllowsValidation()
    {
        var directory = new TeamDirectory([
            new TeamMemberInput(200, "alice"),
            new TeamMemberInput(201, "bob"),
            new TeamMemberInput(202, "charlie"),
        ]);

        Assert.Equal(3, directory.Count);
        Assert.Equal((ulong)200, directory.FindDiscordId("ALICE"));
        Assert.True(directory.CanValidateAnswer(201));
        Assert.False(directory.CanValidateAnswer(999));
    }
}
