using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace Sirh.IntegrationTests;

public sealed class OpenApiEndpointTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public OpenApiEndpointTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task OpenApi_Document_Should_Expose_Bearer_Security_Scheme_And_Global_Requirement()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(content);

        var bearer = json.RootElement
            .GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("Bearer");

        bearer.GetProperty("type").GetString().ShouldBe("http");
        bearer.GetProperty("scheme").GetString().ShouldBe("bearer");
        bearer.GetProperty("bearerFormat").GetString().ShouldBe("JWT");

        var securityArray = json.RootElement.GetProperty("security");
        securityArray.GetArrayLength().ShouldBeGreaterThan(0);
        securityArray.EnumerateArray()
            .Any(item => item.TryGetProperty("Bearer", out _))
            .ShouldBeTrue();
    }

    [Fact]
    public async Task Root_Endpoint_In_Development_Should_Redirect_To_Scalar()
    {
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await noRedirectClient.GetAsync("/");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location?.OriginalString.ShouldBe("/scalar/v1");
    }

    [Fact]
    public async Task OpenApi_Document_Should_Expose_CamelCase_Enum_Values_For_Query_Parameters()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var content = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(content);
        var root = json.RootElement;

        var statusEnum = GetQueryParameterEnumValues(root, "/api/v1/rse-ideas", "status");
        statusEnum.ShouldContain("submitted");
        statusEnum.ShouldContain("treated");
        statusEnum.ShouldNotContain("Submitted");

        var categoryEnum = GetQueryParameterEnumValues(root, "/api/v1/common-documents", "category");
        categoryEnum.ShouldContain("rseReport");
        categoryEnum.ShouldContain("rseInvestigation");
        categoryEnum.ShouldNotContain("RseReport");
    }

    private static string[] GetQueryParameterEnumValues(JsonElement root, string path, string parameterName)
    {
        var parameters = root
            .GetProperty("paths")
            .GetProperty(path)
            .GetProperty("get")
            .GetProperty("parameters");

        var param = parameters.EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == parameterName);

        var schema = param.GetProperty("schema");
        if (schema.TryGetProperty("$ref", out var refProp))
        {
            var refPath = refProp.GetString()!;
            const string prefix = "#/components/schemas/";
            refPath.StartsWith(prefix, StringComparison.Ordinal).ShouldBeTrue();
            var schemaName = refPath[prefix.Length..];
            schema = root.GetProperty("components").GetProperty("schemas").GetProperty(schemaName);
        }

        schema.TryGetProperty("enum", out var enumProp)
            .ShouldBeTrue($"Expected 'enum' property on schema for '{parameterName}' at '{path}', got: {param.GetRawText()}");

        return enumProp
            .EnumerateArray()
            .Select(e => e.GetString()!)
            .ToArray();
    }
}
