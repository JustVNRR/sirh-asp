using Shouldly;
using Sirh.Modules.Health.Application.Options;
using Sirh.Modules.Health.Infrastructure.Jobs;
using Xunit;

namespace Sirh.UnitTests.Health;

public sealed class DailyHealthRemindersSchedulingTests
{
    [Fact]
    public void ComputeDelayUntilNextRun_Should_Schedule_Same_Day_Before_Target_And_Next_Day_After_Target()
    {
        var timeZone = HealthRemindersOptions.ResolveTimeZone("Europe/Paris");
        var options = new HealthRemindersOptions
        {
            RunAtHourLocal = 4,
            RunAtMinuteLocal = 0,
            TimeZoneId = "Europe/Paris"
        };

        // 02:30 UTC in December == 03:30 CET (Europe/Paris) -> 30 minutes before 04:00 CET
        var beforeRunUtc = new DateTime(2026, 12, 11, 2, 30, 0, DateTimeKind.Utc);
        var delayBefore = DailyHealthRemindersBackgroundService.ComputeDelayUntilNextRun(beforeRunUtc, options, timeZone);
        delayBefore.ShouldBe(TimeSpan.FromMinutes(30));

        // 03:00 UTC in December == 04:00 CET -> must schedule next day (24h)
        var atRunUtc = new DateTime(2026, 12, 11, 3, 0, 0, DateTimeKind.Utc);
        var delayAt = DailyHealthRemindersBackgroundService.ComputeDelayUntilNextRun(atRunUtc, options, timeZone);
        delayAt.ShouldBe(TimeSpan.FromHours(24));
    }

    [Fact]
    public void ComputeDelayUntilNextRun_Should_Handle_Spring_Forward_Invalid_Local_Hour()
    {
        var timeZone = HealthRemindersOptions.ResolveTimeZone("Europe/Paris");
        var options = new HealthRemindersOptions
        {
            RunAtHourLocal = 2,
            RunAtMinuteLocal = 30,
            TimeZoneId = "Europe/Paris"
        };

        // Last Sunday of March 2026 is 2026-03-29: 02:00..02:59 local time does not exist in Europe/Paris.
        var utcJustAfterMidnight = new DateTime(2026, 3, 29, 0, 10, 0, DateTimeKind.Utc);
        var delay = DailyHealthRemindersBackgroundService.ComputeDelayUntilNextRun(utcJustAfterMidnight, options, timeZone);

        delay.ShouldBeGreaterThan(TimeSpan.Zero);
        var scheduledUtc = utcJustAfterMidnight.Add(delay);
        var scheduledLocal = TimeZoneInfo.ConvertTimeFromUtc(scheduledUtc, timeZone);
        scheduledLocal.Hour.ShouldBe(3);
        scheduledLocal.Minute.ShouldBe(30);
    }
}
