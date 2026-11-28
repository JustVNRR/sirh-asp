using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Sirh.BuildingBlocks.Application.Querying;

namespace Sirh.Api.Infrastructure;

/// <summary>
/// Maps <see cref="CaseInsensitiveEnum{TEnum}"/> parameters in OpenAPI schemas to string enums
/// using camelCase names matching the API's JSON serialization convention.
/// </summary>
public sealed class CaseInsensitiveEnumSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var rawType = context.ParameterDescription?.Type ?? context.JsonTypeInfo.Type;
        var type = Nullable.GetUnderlyingType(rawType) ?? rawType;

        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(CaseInsensitiveEnum<>))
        {
            return Task.CompletedTask;
        }

        var enumType = type.GetGenericArguments()[0];

        schema.Type = schema.Type.HasValue && schema.Type.Value.HasFlag(JsonSchemaType.Null)
            ? JsonSchemaType.String | JsonSchemaType.Null
            : JsonSchemaType.String;
        schema.Format = null;
        schema.Properties?.Clear();
        schema.Required?.Clear();
        schema.Enum = Enum.GetNames(enumType)
            .Select(name => (JsonNode)JsonValue.Create(JsonNamingPolicy.CamelCase.ConvertName(name)))
            .ToList();

        return Task.CompletedTask;
    }
}
