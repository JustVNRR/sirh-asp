using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Application.Abstractions;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Application.Options;
using Sirh.Modules.Notifications.Application.Services;
using Sirh.Modules.Notifications.Domain.Enums;
using Sirh.Modules.Notifications.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Infrastructure.Realtime;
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

        var publisher = CreatePublisher(dbContext, repository, emailService, clock);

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

        var publisher = CreatePublisher(dbContext, repository, emailService, clock);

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
        var publisher = CreatePublisher(
            dbContext,
            new NotificationRepository(dbContext),
            Substitute.For<IEmailService>(),
            clock);

        await Should.ThrowAsync<ArgumentException>(() => publisher.PublishAsync(
            new PublishNotificationItem(
                Guid.CreateVersion7(),
                "InvalidCategory",
                null,
                null,
                "Sujet",
                "Contenu")));
    }

    [Fact]
    public async Task PublishEventAsync_Should_Respect_Policy_Channels_Disabled_State_And_Target_Roles()
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc));
        var currentUser = Substitute.For<ICurrentUser>();

        await using var dbContext = CreateDbContext(clock, currentUser);
        await new NotificationsDbSeeder(dbContext).SeedAsync();

        var subjectEmpId = Guid.CreateVersion7();
        var hrUserId = Guid.CreateVersion7();
        var hrEmpId = Guid.CreateVersion7();

        var hrLookup = Substitute.For<IHumanResourcesLookup>();
        hrLookup.GetEmployeeContactsByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, EmployeeContactDto>
            {
                [subjectEmpId] = new(subjectEmpId, Guid.CreateVersion7(), "Alice", "Test", "alice@nova-conseil.fr", true)
            });
        hrLookup.GetActiveEmployeesByUserIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new EmployeeContactDto(hrEmpId, hrUserId, "Laura", "RH", "laura@nova-conseil.fr", true)]);

        var identityLookup = Substitute.For<IIdentityUserProvisioningService>();
        identityLookup.GetUserIdsByRoleAsync("HR", Arg.Any<CancellationToken>())
            .Returns([hrUserId]);

        var emailService = Substitute.For<IEmailService>();
        var broker = new InMemoryNotificationRealtimeBroker();
        using var sub = broker.Subscribe(subjectEmpId);

        var publisher = new NotificationPublisher(
            new NotificationRepository(dbContext),
            new NotificationPolicyRepository(dbContext),
            new NotificationRecipientResolver(hrLookup, identityLookup),
            broker,
            emailService,
            clock,
            NullLogger<NotificationPublisher>.Instance);

        // Configure RSE policy: email-only (InAppEnabled = false) + targetRoleCodes = ["HR"]
        var policyRepo = new NotificationPolicyRepository(dbContext);
        var rsePolicy = (await policyRepo.GetByEventTypeAsync(NotificationEventTypes.RseIdeaStatusChanged))!;
        rsePolicy.Update(true, inAppEnabled: false, emailEnabled: true, [], notifySubjectEmployee: true, ["HR"]);
        await policyRepo.SaveChangesAsync();

        var res = await publisher.PublishEventAsync(new PublishEventNotificationRequest(
            NotificationEventTypes.RseIdeaStatusChanged,
            subjectEmpId,
            "RseIdea",
            Guid.CreateVersion7(),
            "RSE",
            "Contenu"));

        res.NotificationsCreated.ShouldBe(2);
        res.EmailsSent.ShouldBe(2);

        // Email-only notifications must not broadcast an SSE in-app alert
        sub.Reader.TryRead(out _).ShouldBeFalse();

        // Notifications exist in DB for email tracking, but are hidden from in-app badge/inbox
        var stored = await dbContext.Notifications.ToListAsync();
        stored.Count.ShouldBe(2);
        stored.ShouldAllBe(n => !n.IsVisibleInApp && n.EmailSent);
        (await new NotificationRepository(dbContext).GetUnreadCountAsync(subjectEmpId)).ShouldBe(0);

        // Disable policy -> 0 notifications created
        rsePolicy.Update(false, false, true, [], true, ["HR"]);
        await policyRepo.SaveChangesAsync();

        var disabledRes = await publisher.PublishEventAsync(new PublishEventNotificationRequest(
            NotificationEventTypes.RseIdeaStatusChanged,
            subjectEmpId,
            "RseIdea",
            Guid.CreateVersion7(),
            "RSE",
            "Contenu"));
        disabledRes.NotificationsCreated.ShouldBe(0);
    }

    private static NotificationPublisher CreatePublisher(
        NotificationsDbContext dbContext,
        NotificationRepository repository,
        IEmailService emailService,
        IDateTimeProvider clock) =>
        new(
            repository,
            new NotificationPolicyRepository(dbContext),
            new NotificationRecipientResolver(
                Substitute.For<IHumanResourcesLookup>(),
                Substitute.For<IIdentityUserProvisioningService>()),
            Substitute.For<INotificationRealtimeBroker>(),
            emailService,
            clock,
            NullLogger<NotificationPublisher>.Instance);

    private static NotificationsDbContext CreateDbContext(IDateTimeProvider clock, ICurrentUser currentUser)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase($"notif-unit-{Guid.NewGuid():N}")
            .AddInterceptors(new AuditableEntityInterceptor(clock, currentUser))
            .Options;

        return new NotificationsDbContext(options);
    }
}
