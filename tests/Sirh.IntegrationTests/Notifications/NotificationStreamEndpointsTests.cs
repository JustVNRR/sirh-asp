using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shouldly;
using Sirh.BuildingBlocks.Application.Pagination;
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

public sealed class NotificationStreamEndpointsTests
{
    private const string AdminEmail = "admin.rh@nova-conseil.fr";
    private const string DemoPassword = "SirhDemo123!";
    private const string UserPassword = "NewEmployee123!";

    private static readonly JsonSerializerOptions ApiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    [Fact]
    public async Task Stream_Should_Return_401_For_Anonymous_And_403_When_User_Has_No_Employee_Profile()
    {
        using var factory = new ApiWebApplicationFactory();
        using var anonClient = factory.CreateClient();

        var anonResp = await anonClient.GetAsync("/api/v1/notifications/stream", HttpCompletionOption.ResponseHeadersRead);
        anonResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var adminClient = await CreateAuthenticatedClientAsync(factory, AdminEmail, DemoPassword);
        var noEmployeeResp = await adminClient.GetAsync("/api/v1/notifications/stream", HttpCompletionOption.ResponseHeadersRead);
        noEmployeeResp.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Stream_Should_Push_Connected_Notification_And_UnreadCount_Events_Isolated_Per_Employee()
    {
        using var factory = new ApiWebApplicationFactory();
        using var adminClient = await CreateAuthenticatedClientAsync(factory, AdminEmail, DemoPassword);

        var companyId = (await adminClient.GetFromJsonAsync<PagedResult<CompanyDto>>("/api/v1/companies"))!.Items.First().Id;
        var empA = await CreateEmployeeAsync(adminClient, companyId, "Mme", "Clara", "StreamA", [IdentityRoles.Employee]);
        var empB = await CreateEmployeeAsync(adminClient, companyId, "M", "Lucas", "StreamB", [IdentityRoles.Employee]);

        using var empAClient = await CreateAuthenticatedClientAsync(factory, empA.Email, UserPassword);
        using var empBClient = await CreateAuthenticatedClientAsync(factory, empB.Email, UserPassword);
        using var testCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        using var streamReqA = new HttpRequestMessage(HttpMethod.Get, "/api/v1/notifications/stream");
        using var streamRespA = await empAClient.SendAsync(streamReqA, HttpCompletionOption.ResponseHeadersRead, testCts.Token);
        streamRespA.StatusCode.ShouldBe(HttpStatusCode.OK);
        streamRespA.Content.Headers.ContentType?.MediaType.ShouldBe("text/event-stream");
        streamRespA.Headers.CacheControl?.NoCache.ShouldBeTrue();
        streamRespA.Headers.TryGetValues("X-Accel-Buffering", out var accelValues).ShouldBeTrue();
        accelValues.ShouldContain("no");

        using var streamReqB = new HttpRequestMessage(HttpMethod.Get, "/api/v1/notifications/stream");
        using var streamRespB = await empBClient.SendAsync(streamReqB, HttpCompletionOption.ResponseHeadersRead, testCts.Token);
        streamRespB.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var readerA = new StreamReader(await streamRespA.Content.ReadAsStreamAsync(testCts.Token));
        using var readerB = new StreamReader(await streamRespB.Content.ReadAsStreamAsync(testCts.Token));

        // 1. Both receive initial 'connected' snapshot with unreadCount = 0
        var connectedA = await ReadNextSseEventAsync(readerA, testCts.Token);
        connectedA.Event.ShouldBe("connected");
        JsonSerializer.Deserialize<UnreadCountDto>(connectedA.Data, ApiJsonOptions)!.UnreadCount.ShouldBe(0);

        var connectedB = await ReadNextSseEventAsync(readerB, testCts.Token);
        connectedB.Event.ShouldBe("connected");
        JsonSerializer.Deserialize<UnreadCountDto>(connectedB.Data, ApiJsonOptions)!.UnreadCount.ShouldBe(0);

        // 2. Employee A submits an RSE idea and Admin treats it -> Employee A receives real-time SSE 'notification'
        var createIdeaResp = await empAClient.PostAsJsonAsync(
            "/api/v1/rse-ideas",
            new { locationId = (Guid?)null, title = "Compost café", ideaContent = "Valoriser le marc de café." });
        createIdeaResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var idea = (await createIdeaResp.Content.ReadFromJsonAsync<RseIdeaDto>(ApiJsonOptions))!;

        var treatResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/rse-ideas/{idea.Id}/status",
            new TreatRseIdeaRequest(RseIdeaStatus.Treated, "Bonne idée !"));
        treatResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        var notifEvent = await ReadNextSseEventAsync(readerA, testCts.Token);
        notifEvent.Event.ShouldBe("notification");
        notifEvent.Id.ShouldNotBeNullOrWhiteSpace();
        var pushedDto = JsonSerializer.Deserialize<NotificationDto>(notifEvent.Data, ApiJsonOptions);
        pushedDto.ShouldNotBeNull();
        pushedDto.Id.ToString("D").ShouldBe(notifEvent.Id);
        pushedDto.Category.ShouldBe(NotificationCategory.RseUpdate);
        pushedDto.ReferenceEntity.ShouldBe("RseIdea");
        pushedDto.ReferenceId.ShouldBe(idea.Id);
        pushedDto.Content.ShouldContain("Traitée");

        // 3. Employee A marks the notification as read -> receives real-time 'unread-count' = 0
        (await empAClient.PatchAsync($"/api/v1/notifications/{pushedDto.Id}/read", null))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var unreadEvent = await ReadNextSseEventAsync(readerA, testCts.Token);
        unreadEvent.Event.ShouldBe("unread-count");
        JsonSerializer.Deserialize<UnreadCountDto>(unreadEvent.Data, ApiJsonOptions)!.UnreadCount.ShouldBe(0);

        // 4. Verify Employee B never received Employee A's notification
        using var waitBCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var extraReadB = await TryReadLineWithTimeoutAsync(readerB, waitBCts.Token);
        extraReadB.ShouldBeNull();
    }

    private static async Task<(string? Id, string Event, string Data)> ReadNextSseEventAsync(
        StreamReader reader,
        CancellationToken cancellationToken)
    {
        string? id = null;
        string? eventType = null;
        var dataLines = new List<string>();

        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new EndOfStreamException("SSE stream ended unexpectedly before an event was received.");
            }

            if (line.Length == 0)
            {
                if (eventType is not null || dataLines.Count > 0)
                {
                    return (id, eventType ?? "message", string.Join('\n', dataLines));
                }

                continue;
            }

            if (line.StartsWith(':'))
            {
                continue;
            }

            if (line.StartsWith("id:", StringComparison.Ordinal))
            {
                id = line[3..].Trim();
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventType = line[6..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataLines.Add(line[5..].TrimStart());
            }
        }
    }

    private static async Task<string?> TryReadLineWithTimeoutAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLineAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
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
