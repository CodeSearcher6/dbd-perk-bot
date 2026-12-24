using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class ChallengeTests
{
    [Fact]
    public void WeekKeyIsIso() => Assert.Equal("2027-W01", ChallengeService.WeekKey(new DateTime(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void WeekEndsNextMondayUtc()
    {
        var end = ChallengeService.WeekEndsUtc(new DateTime(2026, 12, 23, 15, 0, 0, DateTimeKind.Utc));
        Assert.Equal(DateTimeKind.Utc, end.Kind);
        Assert.Equal(new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc), end);
        Assert.Equal(1798416000, new DateTimeOffset(end).ToUnixTimeSeconds());
    }

    [Fact]
    public void SameWeekSameBuildAndDoneOnce()
    {
        using var env = new TestEnv();
        var service = new ChallengeService(env.Store(), env.Db);

        var a = service.ForWeek("2026-W52");
        var b = service.ForWeek("2026-W52");
        Assert.Equal(a.Survivor.Select(p => p.Name), b.Survivor.Select(p => p.Name));
        Assert.Equal(4, a.Survivor.Count);
        Assert.Equal(4, a.Survivor.Select(p => p.Name).Distinct().Count());

        Assert.True(service.MarkDone(1, "2026-W52", "survivor"));
        Assert.False(service.MarkDone(1, "2026-W52", "survivor"));
        Assert.True(service.MarkDone(1, "2026-W52", "killer"));
        Assert.Equal(1, service.CountDone("2026-W52", "survivor"));
        Assert.Equal((1UL, 2), service.Leaderboard().Single());
    }
}
