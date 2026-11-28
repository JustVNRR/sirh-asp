using Shouldly;
using Sirh.BuildingBlocks.Application.Querying;
using Xunit;

namespace Sirh.UnitTests.Querying;

public sealed class CaseInsensitiveEnumTests
{
    public enum SampleStatus
    {
        Submitted = 1,
        RseReport = 2
    }

    [Theory]
    [InlineData("Submitted", SampleStatus.Submitted)]
    [InlineData("submitted", SampleStatus.Submitted)]
    [InlineData("SUBMITTED", SampleStatus.Submitted)]
    [InlineData(" rseReport ", SampleStatus.RseReport)]
    public void TryParse_Should_Succeed_Case_Insensitively(string raw, SampleStatus expected)
    {
        CaseInsensitiveEnum<SampleStatus>.TryParse(raw, null, out var parsed).ShouldBeTrue();
        parsed.Value.ShouldBe(expected);

        SampleStatus implicitValue = parsed;
        implicitValue.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bogus")]
    [InlineData("999")]
    [InlineData("1")]
    [InlineData("-1")]
    public void TryParse_Should_Fail_For_Blank_Invalid_Or_Numeric_Values(string? raw)
    {
        CaseInsensitiveEnum<SampleStatus>.TryParse(raw, null, out var parsed).ShouldBeFalse();
        parsed.ShouldBe(default);
    }

    [Fact]
    public void Parse_Should_Return_Value_When_Valid_And_Throw_When_Invalid()
    {
        var valid = CaseInsensitiveEnum<SampleStatus>.Parse("rseReport", null);
        valid.Value.ShouldBe(SampleStatus.RseReport);

        Should.Throw<FormatException>(() => CaseInsensitiveEnum<SampleStatus>.Parse("bogus", null));
        Should.Throw<FormatException>(() => CaseInsensitiveEnum<SampleStatus>.Parse("1", null));
    }
}
