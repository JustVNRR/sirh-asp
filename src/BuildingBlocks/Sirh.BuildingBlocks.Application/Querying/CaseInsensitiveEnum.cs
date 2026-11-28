using System.Diagnostics.CodeAnalysis;

namespace Sirh.BuildingBlocks.Application.Querying;

/// <summary>
/// Case-insensitive query/route parameter wrapper for enums implementing <see cref="IParsable{TSelf}"/>.
/// Aligns Minimal API parameter binding with the API's camelCase JSON enum convention.
/// </summary>
public readonly record struct CaseInsensitiveEnum<TEnum>(TEnum Value)
    : IParsable<CaseInsensitiveEnum<TEnum>>
    where TEnum : struct, Enum
{
    public static CaseInsensitiveEnum<TEnum> Parse(string s, IFormatProvider? provider)
        => TryParse(s, provider, out var result)
            ? result
            : throw new FormatException(
                $"Invalid value '{s}' for {typeof(TEnum).Name}. Allowed values: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out CaseInsensitiveEnum<TEnum> result)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            result = default;
            return false;
        }

        var trimmed = s.Trim();

        // Reject raw numeric literals (e.g. "0", "999", "-1") so only enum names are accepted.
        if (long.TryParse(trimmed, out _))
        {
            result = default;
            return false;
        }

        if (Enum.TryParse<TEnum>(trimmed, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
        {
            result = new(parsed);
            return true;
        }

        result = default;
        return false;
    }

    public static implicit operator TEnum(CaseInsensitiveEnum<TEnum> wrapper) => wrapper.Value;

    public override string ToString() => Value.ToString();
}
