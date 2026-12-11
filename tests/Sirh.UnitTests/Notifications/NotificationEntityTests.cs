using Shouldly;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;
using Xunit;

namespace Sirh.UnitTests.Notifications;

public sealed class NotificationEntityTests
{
    [Fact]
    public void Constructor_Should_Initialize_Email_State_Based_On_SendEmail_And_Address()
    {
        var employeeId = Guid.CreateVersion7();

        var inAppOnly = new Notification(
            employeeId,
            NotificationCategory.RseUpdate,
            "RseIdea",
            Guid.CreateVersion7(),
            "  Sujet RSE  ",
            "  Contenu RSE  ");

        inAppOnly.Subject.ShouldBe("Sujet RSE");
        inAppOnly.Content.ShouldBe("Contenu RSE");
        inAppOnly.EmailStatus.ShouldBe(NotificationEmailStatus.NotRequested);
        inAppOnly.RecipientEmail.ShouldBeNull();
        inAppOnly.EmailSent.ShouldBeFalse();

        var missingEmail = new Notification(
            employeeId,
            NotificationCategory.System,
            null,
            null,
            "Sujet",
            "Contenu",
            recipientEmail: "   ",
            sendEmail: true);

        missingEmail.EmailStatus.ShouldBe(NotificationEmailStatus.NotRequested);
        missingEmail.RecipientEmail.ShouldBeNull();

        var withEmail = new Notification(
            employeeId,
            NotificationCategory.MedicalVisitReminder,
            "MedicalVisit",
            Guid.CreateVersion7(),
            "Rappel",
            "Votre visite",
            recipientEmail: "  alice@nova-conseil.fr ",
            sendEmail: true);

        withEmail.EmailStatus.ShouldBe(NotificationEmailStatus.Pending);
        withEmail.RecipientEmail.ShouldBe("alice@nova-conseil.fr");
    }

    [Fact]
    public void MarkAsRead_Should_Be_Idempotent_And_Normalize_To_Utc()
    {
        var notification = new Notification(
            Guid.CreateVersion7(),
            NotificationCategory.System,
            null,
            null,
            "Info",
            "Contenu");

        var firstUnspecified = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Unspecified);
        var secondLater = new DateTime(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);

        notification.MarkAsRead(firstUnspecified);

        notification.IsRead.ShouldBeTrue();
        notification.ReadAtUtc.ShouldNotBeNull();
        notification.ReadAtUtc.Value.Kind.ShouldBe(DateTimeKind.Utc);
        notification.ReadAtUtc.Value.ShouldBe(DateTime.SpecifyKind(firstUnspecified, DateTimeKind.Utc));

        notification.MarkAsRead(secondLater);
        notification.ReadAtUtc.Value.ShouldBe(DateTime.SpecifyKind(firstUnspecified, DateTimeKind.Utc));
    }

    [Fact]
    public void MarkEmailFailed_And_MarkEmailSent_Should_Track_Attempts_And_Truncate_Error()
    {
        var notification = new Notification(
            Guid.CreateVersion7(),
            NotificationCategory.DocumentExpiryAlert,
            "RqthCertificate",
            Guid.CreateVersion7(),
            "Alerte",
            "Expiration proche",
            "bob@nova-conseil.fr",
            sendEmail: true);

        var longError = new string('X', 700);
        notification.MarkEmailFailed(longError);

        notification.EmailSent.ShouldBeFalse();
        notification.EmailStatus.ShouldBe(NotificationEmailStatus.Failed);
        notification.EmailAttemptCount.ShouldBe(1);
        notification.EmailLastError.ShouldNotBeNull();
        notification.EmailLastError.Length.ShouldBe(500);
        notification.EmailSentAtUtc.ShouldBeNull();

        var sentAt = new DateTime(2026, 12, 11, 11, 30, 0, DateTimeKind.Utc);
        notification.MarkEmailSent(sentAt);

        notification.EmailSent.ShouldBeTrue();
        notification.EmailStatus.ShouldBe(NotificationEmailStatus.Sent);
        notification.EmailAttemptCount.ShouldBe(2);
        notification.EmailLastError.ShouldBeNull();
        notification.EmailSentAtUtc.ShouldBe(sentAt);
    }
}
