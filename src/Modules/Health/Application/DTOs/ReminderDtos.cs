namespace Sirh.Modules.Health.Application.DTOs;

public sealed record ReminderRunSummary(
    int MedicalVisitRemindersSent,
    int DocumentExpiryAlertsSent,
    int NotificationsCreated,
    int EmailsSent);
