using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Application.Options;
using Sirh.Modules.Notifications.Application.Services;
using Sirh.Modules.Notifications.Domain.Enums;
using Sirh.Modules.Notifications.Infrastructure.Persistence;
using Xunit;

namespace Sirh.UnitTests.Notifications;

public sealed class NotificationPublisherAndRetryTests
{
    [Fact]
    public async Task PublishBatchAsync_Should_Persist_Notifications_Even_When_Smtp_Fails_And_Retry_Should_Recover()
    {
        var now = new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(now);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.Email.Returns("system@nova-conseil.fr");

        await using var dbContext = CreateDbContext(clock, currentUser);
        var repository = new NotificationRepository(dbContext);

        var emailService = Substitute.For<IEmailService>();
        emailService.SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("SMTP server unreachable")));

        var publisher = new NotificationPublisher(
            repository,
            emailService,
            clock,
            NullLogger<NotificationPublisher>.Instance);

        var publishResult = await publisher.PublishBatchAsync(
        [
            new PublishNotificationItem(
                Guid.CreateVersion7(),
                NotificationCategories.MedicalVisitReminder,
                "MedicalVisit",
                Guid.CreateVersion7(),
                "Visite médicale",
                "Contenu visite",
                "alice@nova-conseil.fr",
                SendEmail: true),
            new PublishNotificationItem(
                Guid.CreateVersion7(),
                NotificationCategories.RseUpdate,
                "RseIdea",
                Guid.CreateVersion7(),
                "Idée RSE",
                "Contenu RSE",
                SendEmail: false)
        ]);

        publishResult.NotificationsCreated.ShouldBe(2);
        publishResult.EmailsSent.ShouldBe(0);

        var saved = await dbContext.Notifications.OrderBy(n => n.Category).ToListAsync();
        saved.Count.ShouldBe(2);
        saved[0].EmailStatus.ShouldBe(NotificationEmailStatus.Failed);
        saved[0].EmailAttemptCount.ShouldBe(1);
        var emailError = saved[0].EmailLastError.ShouldNotBeNull();
        emailError.ShouldContain("SMTP server unreachable");
        saved[1].EmailStatus.ShouldBe(NotificationEmailStatus.NotRequested);

        // Next retry succeeds
        emailService.SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        clock.UtcNow.Returns(now.AddMinutes(5));
        var retryJob = new NotificationEmailRetryJob(
            repository,
            emailService,
            clock,
            Options.Create(new NotificationEmailRetryOptions
            {
                Enabled = true,
                MaxAttempts = 3,
                BatchSize = 20
            }),
            NullLogger<NotificationEmailRetryJob>.Instance);

        var retrySummary = await retryJob.RunAsync();
        retrySummary.Processed.ShouldBe(1);
        retrySummary.Succeeded.ShouldBe(1);
        retrySummary.Failed.ShouldBe(0);

        var retried = await dbContext.Notifications.SingleAsync(n => n.Id == saved[0].Id);
        retried.EmailSent.ShouldBeTrue();
        retried.EmailStatus.ShouldBe(NotificationEmailStatus.Sent);
        retried.EmailAttemptCount.ShouldBe(2);
        retried.EmailLastError.ShouldBeNull();
    }

    [Fact]
    public async Task EmailRetryJob_Should_Stop_Retrying_After_MaxAttempts()
    {
        var now = new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(now);

        var currentUser = Substitute.For<ICurrentUser>();
        await using var dbContext = CreateDbContext(clock, currentUser);
        var repository = new NotificationRepository(dbContext);

        var emailService = Substitute.For<IEmailService>();
        emailService.SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("SMTP down")));

        var publisher = new NotificationPublisher(
            repository,
            emailService,
            clock,
            NullLogger<NotificationPublisher>.Instance);

        await publisher.PublishAsync(new PublishNotificationItem(
            Guid.CreateVersion7(),
            NotificationCategories.System,
            null,
            null,
            "Sujet",
            "Message",
            "bob@nova-conseil.fr",
            SendEmail: true));

        var retryJob = new NotificationEmailRetryJob(
            repository,
            emailService,
            clock,
            Options.Create(new NotificationEmailRetryOptions
            {
                Enabled = true,
                MaxAttempts = 2,
                BatchSize = 20
            }),
            NullLogger<NotificationEmailRetryJob>.Instance);

        var firstRetry = await retryJob.RunAsync();
        firstRetry.Processed.ShouldBe(1);
        firstRetry.Failed.ShouldBe(1);

        // Attempt count is now 2 == MaxAttempts: subsequent run must ignore it.
        var secondRetry = await retryJob.RunAsync();
        secondRetry.Processed.ShouldBe(0);
    }

    [Fact]
    public async Task PublishAsync_Should_Throw_On_Unknown_Category()
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(DateTime.UtcNow);
        var currentUser = Substitute.For<ICurrentUser>();

        await using var dbContext = CreateDbContext(clock, currentUser);
        var publisher = new NotificationPublisher(
            new NotificationRepository(dbContext),
            Substitute.For<IEmailService>(),
            clock,
            NullLogger<NotificationPublisher>.Instance);

        await Should.ThrowAsync<ArgumentException>(() => publisher.PublishAsync(
            new PublishNotificationItem(
                Guid.CreateVersion7(),
                "InvalidCategory",
                null,
                null,
                "Sujet",
                "Contenu")));
    }

    private static NotificationsDbContext CreateDbContext(IDateTimeProvider clock, ICurrentUser currentUser)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase($"notif-unit-{Guid.NewGuid():N}")
            .AddInterceptors(new AuditableEntityInterceptor(clock, currentUser))
            .Options;

        return new NotificationsDbContext(options);
    }
}
