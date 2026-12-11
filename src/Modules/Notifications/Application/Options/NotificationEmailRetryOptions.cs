namespace Sirh.Modules.Notifications.Application.Options;

public sealed class NotificationEmailRetryOptions
{
    public const string SectionName = "Notifications:EmailRetry";

    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public int BatchSize { get; set; } = 50;
}
