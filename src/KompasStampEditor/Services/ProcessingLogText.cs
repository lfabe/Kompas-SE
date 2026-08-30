namespace KompasStampEditor.Services;

public static class ProcessingLogText
{
    public static string Append(string currentText, string message) => string.IsNullOrEmpty(currentText)
        ? message
        : $"{currentText}{Environment.NewLine}{message}";
}
