using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampDateValueTests
{
    [Fact]
    public void Format_UsesDayMonthAndTwoDigitYear()
    {
        var value = new DateOnly(2026, 8, 9);

        Assert.Equal("09.08.26", StampDateValue.Format(value));
    }

    [Theory]
    [InlineData("29.08.2026", "29.08.26")]
    [InlineData(" 1.2.2026 ", "01.02.26")]
    [InlineData("29.08.26", "29.08.26")]
    [InlineData(" 1.2.26 ", "01.02.26")]
    [InlineData("", "")]
    public void TryNormalize_AcceptsSupportedDates(string input, string expected)
    {
        Assert.True(StampDateValue.TryNormalize(input, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("31.02.26")]
    [InlineData("29.02.25")]
    [InlineData("31.02.2026")]
    [InlineData("29.02.2025")]
    [InlineData("2026-08-29")]
    [InlineData("текст")]
    public void TryNormalize_RejectsInvalidDates(string input)
    {
        Assert.False(StampDateValue.TryNormalize(input, out _));
    }
}
