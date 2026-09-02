using System.Text;
using System.Text.RegularExpressions;

namespace KompasStampEditor.Services;

public static partial class StampValueSanitizer
{
    private const int DefaultMaxLength = 20;
    private const int NoticeNumberMaxLength = 15;

    private static readonly HashSet<string> PersonFields =
    [
        "Разработал",
        "Проверил",
        "Т.контр.",
        "Н.контр.",
        "Утвердил",
    ];

    private const string OrganizationSymbols = ".&,'\"«»()-/–—№:+";
    private const string PersonSymbols = " .'-";
    private const string ForbiddenDefaultSymbols = "\r\n\t\\/:*?\"<>|";

    public static string Sanitize(string fieldName, string? value)
    {
        var text = value?.Trim() ?? string.Empty;

        return fieldName switch
        {
            "Литера" => Truncate(Filter(text.ToUpperInvariant(), IsLiteraCharacter), 2),
            "Организация" => NormalizeFiltered(text, IsOrganizationCharacter, DefaultMaxLength),
            "Изм." => Truncate(Filter(text, char.IsDigit), 2),
            "Лист" => Truncate(Filter(text, IsSheetCharacter), 5),
            "Номер ИИ" => NormalizeFiltered(text, IsOrganizationCharacter, NoticeNumberMaxLength),
            _ when PersonFields.Contains(fieldName) => NormalizeFiltered(text, IsPersonCharacter, DefaultMaxLength),
            _ => Truncate(CollapseWhitespace(Filter(text, character => !ForbiddenDefaultSymbols.Contains(character))), DefaultMaxLength),
        };
    }

    private static string NormalizeFiltered(string value, Func<char, bool> predicate, int maxLength) =>
        Truncate(CollapseWhitespace(Filter(value, predicate)).Trim(), maxLength);

    private static bool IsLiteraCharacter(char character) =>
        char.IsDigit(character) ||
        character is >= 'A' and <= 'Z' ||
        character is >= 'А' and <= 'Я' ||
        character == 'Ё';

    private static bool IsOrganizationCharacter(char character) =>
        char.IsLetterOrDigit(character) || char.IsWhiteSpace(character) || OrganizationSymbols.Contains(character);

    private static bool IsSheetCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '-' or '.';

    private static bool IsPersonCharacter(char character) =>
        char.IsLetter(character) || PersonSymbols.Contains(character);

    private static string Filter(string value, Func<char, bool> predicate)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (predicate(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string CollapseWhitespace(string value) => WhitespaceRegex().Replace(value, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
