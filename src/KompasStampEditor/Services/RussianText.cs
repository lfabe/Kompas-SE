namespace KompasStampEditor.Services;

public static class RussianText
{
    public static string Documents(int count)
    {
        var lastTwoDigits = Math.Abs(count) % 100;
        var lastDigit = lastTwoDigits % 10;
        var word = lastTwoDigits is >= 11 and <= 14
            ? "документов"
            : lastDigit switch
            {
                1 => "документ",
                2 or 3 or 4 => "документа",
                _ => "документов",
            };

        return $"{count} {word}";
    }
}
