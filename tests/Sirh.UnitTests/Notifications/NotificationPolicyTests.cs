using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Sirh.BuildingBlocks.Application.Abstractions;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Domain.Results;
using Sirh.BuildingBlocks.Infrastructure.Persistence;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Application.Services;
using Sirh.Modules.Notifications.Domain.Entities;
using Sirh.Modules.Notifications.Domain.Enums;
using Sirh.Modules.Notifications.Infrastructure.Persistence;
using Xunit;

namespace Sirh.UnitTests.Notifications;

public sealed class NotificationPolicyTests
{
    [Fact]
    public void NotificationPolicy_Should_Normalize_And_Sort_LeadDays_And_TargetRoles()
    {
        var policy = new NotificationPolicy(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            NotificationCategory.DocumentExpiryAlert,
            "Titre de séjour",
            isEnabled: true,
            inAppEnabled: true,
            emailEnabled: true,
            leadDays: [7, 60, 30, 7],
            notifySubjectEmployee: true,
            targetRoleCodes: [" hr ", "admin", "HR"],
            supportsLeadDays: true,
            supportsTargetRoles: true);

        policy.GetLeadDays().ShouldBe([60, 30, 7]);
        policy.GetTargetRoleCodes().ShouldBe(["ADMIN", "HR"]);

        policy.Update(false, false, false, [], false, []);
        policy.IsEnabled.ShouldBeFalse();
        policy.GetLeadDays().ShouldBeEmpty();
        policy.GetTargetRoleCodes().ShouldBeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_Should_Enforce_Business_Validations_And_Optimistic_Concurrency()
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc));
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.Email.Returns("admin.rh@nova-conseil.fr");

        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase($"policy-unit-{Guid.NewGuid():N}")
            .AddInterceptors(new AuditableEntityInterceptor(clock, currentUser))
            .Options;

        await using var db = new NotificationsDbContext(options);
        await new NotificationsDbSeeder(db).SeedAsync();

        var identityLookup = Substitute.For<IIdentityUserProvisioningService>();
        identityLookup.ResolveRoleCodesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var inputs = call.Arg<IReadOnlyCollection<string>>();
                if (inputs.Any(i => i.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase)))
                {
                    return Result.Failure<IReadOnlyList<string>>(
                        Error.Validation("Roles.InvalidRole", "Unknown role(s): UNKNOWN."));
                }

                return Result.Success<IReadOnlyList<string>>(inputs.Select(i => i.ToUpperInvariant()).ToArray());
            });

        var service = new NotificationPolicyService(new NotificationPolicyRepository(db), identityLookup);

        // 1. Unknown eventType -> NotFound
        var missing = await service.GetByEventTypeAsync("doesNotExist");
        missing.IsFailure.ShouldBeTrue();
        missing.Error.Type.ShouldBe(ErrorType.NotFound);

        // 2. Active policy requires at least one channel
        var noChannel = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(true, false, false, [30], true, ["HR"], null));
        noChannel.IsFailure.ShouldBeTrue();
        noChannel.Error.Code.ShouldBe("NotificationPolicies.ChannelRequired");

        // 3. Active policy requires at least one recipient
        var noRecipient = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(true, true, true, [30], false, [], null));
        noRecipient.IsFailure.ShouldBeTrue();
        noRecipient.Error.Code.ShouldBe("NotificationPolicies.RecipientRequired");

        // 4. Out-of-range leadDays rejected
        var invalidLeadDays = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(true, true, true, [0, 400], true, ["HR"], null));
        invalidLeadDays.IsFailure.ShouldBeTrue();
        invalidLeadDays.Error.Code.ShouldBe("NotificationPolicies.InvalidLeadDays");

        // 5. Policy with SupportsLeadDays=false rejects leadDays
        var rseWithLeadDays = await service.UpdateAsync(
            NotificationEventTypes.RseIdeaStatusChanged,
            new UpdateNotificationPolicyRequest(true, true, false, [5], true, [], null));
        rseWithLeadDays.IsFailure.ShouldBeTrue();
        rseWithLeadDays.Error.Code.ShouldBe("NotificationPolicies.LeadDaysNotSupported");

        // 6. Unknown role rejected
        var unknownRole = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(true, true, true, [30], true, ["UNKNOWN"], null));
        unknownRole.IsFailure.ShouldBeTrue();
        unknownRole.Error.Code.ShouldBe("Roles.InvalidRole");

        // 7. Stale RowVersion -> Conflict
        var staleRowVersion = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(
                true,
                true,
                true,
                [60, 30, 7],
                true,
                ["HR", "ADMIN"],
                Convert.ToBase64String([1, 2, 3, 4])));
        staleRowVersion.IsFailure.ShouldBeTrue();
        staleRowVersion.Error.Type.ShouldBe(ErrorType.Conflict);

        // 8. Valid update succeeds
        var current = (await service.GetByEventTypeAsync(NotificationEventTypes.ResidentPermitExpiryAlert)).Value;
        var updated = await service.UpdateAsync(
            NotificationEventTypes.ResidentPermitExpiryAlert,
            new UpdateNotificationPolicyRequest(true, true, true, [60, 30, 7], true, ["hr", "admin"], current.RowVersion));
        updated.IsSuccess.ShouldBeTrue();
        updated.Value.LeadDays.ShouldBe([60, 30, 7]);
        updated.Value.TargetRoleCodes.ShouldBe(["ADMIN", "HR"]);
    }
}
