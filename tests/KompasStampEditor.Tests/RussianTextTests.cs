using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class RussianTextTests
{
    [Theory]
    [InlineData(1, "1 документ")]
    [InlineData(2, "2 документа")]
    [InlineData(5, "5 документов")]
    [InlineData(11, "11 документов")]
    [InlineData(22, "22 документа")]
    public void Documents_UsesCorrectRussianWordForm(int count, string expected)
    {
        Assert.Equal(expected, RussianText.Documents(count));
    }
}
