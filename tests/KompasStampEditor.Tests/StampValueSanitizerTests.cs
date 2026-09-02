using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampValueSanitizerTests
{
    [Theory]
    [InlineData("Разработал", "  Иванов   И.И. 42 ", "Иванов И.И.")]
    [InlineData("Проверил", "O'Connor-Смирнов", "O'Connor-Смирнов")]
    [InlineData("Литера", " а1б ", "А1")]
    [InlineData("Изм.", "a1-23", "12")]
    [InlineData("Лист", " А.1-!Б3 ", "А.1-Б")]
    [InlineData("Организация", "  ООО   «Ромашка» / №1  ", "ООО «Ромашка» / №1")]
    [InlineData("Номер ИИ", "  ИИ № 123456789012345  ", "ИИ № 1234567890")]
    public void Sanitize_AppliesFieldSpecificRules(string fieldName, string input, string expected)
    {
        Assert.Equal(expected, StampValueSanitizer.Sanitize(fieldName, input));
    }

    [Fact]
    public void Sanitize_ReturnsEmptyStringForNull()
    {
        Assert.Equal(string.Empty, StampValueSanitizer.Sanitize("Разработал", null));
    }

    [Fact]
    public void Sanitize_TruncatesDefaultFieldsToTwentyCharacters()
    {
        Assert.Equal("Абвгдеёжзийклмнопрст", StampValueSanitizer.Sanitize("Разработал", "Абвгдеёжзийклмнопрстуф"));
    }
}
