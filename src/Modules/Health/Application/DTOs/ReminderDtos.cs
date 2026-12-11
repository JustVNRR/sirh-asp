namespace Sirh.Modules.Health.Application.DTOs;

public sealed record ReminderRunSummary(
    int MedicalVisitRemindersSent,
    int DocumentExpiryAlerts30DaysSent,
    int DocumentExpiryAlerts7DaysSent,
    int NotificationsCreated,
    int EmailsSent);
