namespace Sirh.Modules.Health.Application.Options;

public sealed class HealthRemindersOptions
{
    public const string SectionName = "Health:Reminders";

    public bool Enabled { get; set; } = true;
    public int RunAtHourLocal { get; set; } = 4;
    public int RunAtMinuteLocal { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Paris";

    public static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.Utc;
            }
        }
    }
}
