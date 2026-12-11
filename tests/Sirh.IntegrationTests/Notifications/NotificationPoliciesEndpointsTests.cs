using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shouldly;
using Sirh.BuildingBlocks.Application.Contracts;
using Sirh.BuildingBlocks.Application.Pagination;
using Sirh.Modules.Health.Application.DTOs;
using Sirh.Modules.HumanResources.Application.DTOs;
using Sirh.Modules.Identity.Application.DTOs;
using Sirh.Modules.Identity.Domain.Constants;
using Sirh.Modules.InternalLife.Application.DTOs;
using Sirh.Modules.InternalLife.Domain.Enums;
using Sirh.Modules.Notifications.Application.DTOs;
using Sirh.Modules.Notifications.Domain.Enums;
using Sirh.Modules.Organization.Application.DTOs;
using Xunit;

namespace Sirh.IntegrationTests.Notifications;

public sealed class NotificationPoliciesEndpointsTests
{
    private const string AdminEmail = "admin.rh@nova-conseil.fr";
    private const string EmployeeEmail = "employe.rh@nova-conseil.fr";
    private const string DemoPassword = "SirhDemo123!";
    private const string UserPassword = "NewEmployee123!";

    private static readonly JsonSerializerOptions ApiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly byte[] MinimalPdfBytes =
        Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<<>>\n%%EOF\n");

    [Fact]
    public async Task NotificationPolicies_And_Manual_Reminders_Should_Require_Manage_Permission()
    {
        using var factory = new ApiWebApplicationFactory();
        using var empClient = await CreateAuthenticatedClientAsync(factory, EmployeeEmail, DemoPassword);
        using var adminClient = await CreateAuthenticatedClientAsync(factory, AdminEmail, DemoPassword);

        // Employee lacks notifications:manage -> 403 Forbidden
        (await empClient.GetAsync("/api/v1/notification-policies")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await empClient.GetAsync("/api/v1/notification-policies/medicalVisitReminder")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await empClient.PutAsJsonAsync(
                "/api/v1/notification-policies/medicalVisitReminder",
                new UpdateNotificationPolicyRequest(true, true, true, [5], true, [], null)))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await empClient.PostAsync("/api/v1/admin/health-reminders/run", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Admin can list all 4 seeded policies & fetch by eventType
        var listResp = await adminClient.GetAsync("/api/v1/notification-policies");
        listResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var policies = await listResp.Content.ReadFromJsonAsync<List<NotificationPolicyDto>>(ApiJsonOptions);
        policies.ShouldNotBeNull();
        policies.Count.ShouldBe(4);
        policies.Select(p => p.EventType).ShouldContain(NotificationEventTypes.ResidentPermitExpiryAlert);

        (await adminClient.GetAsync("/api/v1/notification-policies/unknownEvent")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Updating_NotificationPolicy_Should_Drive_Dynamic_LeadDays_Channels_And_Recipients()
    {
        using var factory = new ApiWebApplicationFactory();
        using var adminClient = await CreateAuthenticatedClientAsync(factory, AdminEmail, DemoPassword);

        var companyId = (await adminClient.GetFromJsonAsync<PagedResult<CompanyDto>>("/api/v1/companies"))!.Items.First().Id;
        var adminEmp = await CreateEmployeeAsync(adminClient, companyId, "Mme", "Laura", "AdminRh", [IdentityRoles.Admin]);
        var empA = await CreateEmployeeAsync(adminClient, companyId, "M", "Karim", "PolicyEmp", [IdentityRoles.Employee]);

        // Create ResidentPermit expiring in 45 days (outside default 30d window)
        var expiry45Days = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(45).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await CreateResidentPermitAsync(adminClient, empA.Id, expiry45Days, "75POL4500");

        // 1. Run with default policy ([30, 7]) -> 0 alert
        var beforeUpdateResp = await adminClient.PostAsync("/api/v1/admin/health-reminders/run", null);
        beforeUpdateResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var beforeSummary = (await beforeUpdateResp.Content.ReadFromJsonAsync<ReminderRunSummary>(ApiJsonOptions))!;
        beforeSummary.DocumentExpiryAlertsSent.ShouldBe(0);

        // 2. Fetch policy, test stale RowVersion -> 409, invalid role -> 400, then update leadDays to [60, 30, 7] & roles ["HR", "ADMIN"]
        var permitPolicy = (await adminClient.GetFromJsonAsync<NotificationPolicyDto>(
            $"/api/v1/notification-policies/{NotificationEventTypes.ResidentPermitExpiryAlert}",
            ApiJsonOptions))!;

        var staleResp = await adminClient.PutAsJsonAsync(
            $"/api/v1/notification-policies/{NotificationEventTypes.ResidentPermitExpiryAlert}",
            new UpdateNotificationPolicyRequest(
                true,
                true,
                true,
                [60, 30, 7],
                true,
                ["HR", "ADMIN"],
                Convert.ToBase64String([9, 8, 7])));
        staleResp.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var invalidRoleResp = await adminClient.PutAsJsonAsync(
            $"/api/v1/notification-policies/{NotificationEventTypes.ResidentPermitExpiryAlert}",
            new UpdateNotificationPolicyRequest(true, true, true, [60, 30, 7], true, ["DOES_NOT_EXIST"], permitPolicy.RowVersion));
        invalidRoleResp.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var updateResp = await adminClient.PutAsJsonAsync(
            $"/api/v1/notification-policies/{NotificationEventTypes.ResidentPermitExpiryAlert}",
            new UpdateNotificationPolicyRequest(true, true, true, [60, 30, 7], true, ["HR", "ADMIN"], permitPolicy.RowVersion));
        updateResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updatedPolicy = (await updateResp.Content.ReadFromJsonAsync<NotificationPolicyDto>(ApiJsonOptions))!;
        updatedPolicy.LeadDays.ShouldBe([60, 30, 7]);
        updatedPolicy.TargetRoleCodes.ShouldBe(["ADMIN", "HR"]);

        // 3. Re-run reminders via endpoint -> now triggers the 60d alert for empA + adminEmp (ADMIN)!
        var afterUpdateResp = await adminClient.PostAsync("/api/v1/admin/health-reminders/run", null);
        afterUpdateResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var afterSummary = (await afterUpdateResp.Content.ReadFromJsonAsync<ReminderRunSummary>(ApiJsonOptions))!;
        afterSummary.DocumentExpiryAlertsSent.ShouldBe(1);
        afterSummary.NotificationsCreated.ShouldBe(2);
        afterSummary.EmailsSent.ShouldBe(2);

        using var empAClient = await CreateAuthenticatedClientAsync(factory, empA.Email, UserPassword);
        var empNotifs = await empAClient.GetFromJsonAsync<PagedResult<NotificationDto>>("/api/v1/notifications", ApiJsonOptions);
        empNotifs.ShouldNotBeNull();
        empNotifs.Items.ShouldContain(n => n.Category == NotificationCategory.DocumentExpiryAlert && n.Subject.Contains("(60j)"));

        using var adminEmpClient = await CreateAuthenticatedClientAsync(factory, adminEmp.Email, UserPassword);
        var adminEmpNotifs = await adminEmpClient.GetFromJsonAsync<PagedResult<NotificationDto>>("/api/v1/notifications", ApiJsonOptions);
        adminEmpNotifs.ShouldNotBeNull();
        adminEmpNotifs.Items.ShouldContain(n => n.Category == NotificationCategory.DocumentExpiryAlert && n.Subject.Contains("(60j)"));

        // 4. Subsequent run is idempotent -> 0 alerts
        var repeatResp = await adminClient.PostAsync("/api/v1/admin/health-reminders/run", null);
        repeatResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var repeatSummary = (await repeatResp.Content.ReadFromJsonAsync<ReminderRunSummary>(ApiJsonOptions))!;
        repeatSummary.DocumentExpiryAlertsSent.ShouldBe(0);
        repeatSummary.NotificationsCreated.ShouldBe(0);

        // 5. Disable rseIdeaStatusChanged policy -> treating an RSE idea produces 0 notifications
        var rsePolicy = (await adminClient.GetFromJsonAsync<NotificationPolicyDto>(
            $"/api/v1/notification-policies/{NotificationEventTypes.RseIdeaStatusChanged}",
            ApiJsonOptions))!;
        (await adminClient.PutAsJsonAsync(
                $"/api/v1/notification-policies/{NotificationEventTypes.RseIdeaStatusChanged}",
                new UpdateNotificationPolicyRequest(false, true, false, [], true, [], rsePolicy.RowVersion)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var ideaResp = await empAClient.PostAsJsonAsync(
            "/api/v1/rse-ideas",
            new { locationId = (Guid?)null, title = "Tri sélectif", ideaContent = "Ajouter des bacs." });
        ideaResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var idea = (await ideaResp.Content.ReadFromJsonAsync<RseIdeaDto>(ApiJsonOptions))!;

        (await adminClient.PatchAsJsonAsync(
                $"/api/v1/rse-ideas/{idea.Id}/status",
                new TreatRseIdeaRequest(RseIdeaStatus.Treated, "Validé")))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var rseNotifs = await empAClient.GetFromJsonAsync<PagedResult<NotificationDto>>(
            "/api/v1/notifications?category=rseUpdate",
            ApiJsonOptions);
        rseNotifs.ShouldNotBeNull();
        rseNotifs.TotalCount.ShouldBe(0);
    }

    private static async Task<EmployeeDetailDto> CreateEmployeeAsync(
        HttpClient adminClient,
        Guid companyId,
        string honorific,
        string firstName,
        string lastName,
        IReadOnlyList<string> roles)
    {
        var response = await adminClient.PostAsJsonAsync(
            "/api/v1/employees",
            new CreateEmployeeRequest(
                companyId,
                null,
                honorific,
                firstName,
                lastName,
                UserPassword,
                roles));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<EmployeeDetailDto>())!;
    }

    private static async Task CreateResidentPermitAsync(
        HttpClient adminClient,
        Guid employeeId,
        string expiryDate,
        string permitNumber)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(employeeId.ToString()), "employeeId");
        form.Add(new StringContent("ResidentPermit"), "documentType");
        form.Add(new StringContent(expiryDate), "expiryDate");
        form.Add(new StringContent(permitNumber), "permitNumber");

        var filePart = new ByteArrayContent(MinimalPdfBytes);
        filePart.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(filePart, "file", "permit.pdf");

        var resp = await adminClient.PostAsync("/api/v1/employee-documents", form);
        resp.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(
        ApiWebApplicationFactory factory,
        string email,
        string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, password));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tokens = (await response.Content.ReadFromJsonAsync<AuthTokensResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return client;
    }
}
