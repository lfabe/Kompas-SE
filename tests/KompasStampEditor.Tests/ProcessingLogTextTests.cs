using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class ProcessingLogTextTests
{
    [Fact]
    public void Append_LeavesTheLastMessageOnTheLastLine()
    {
        var text = ProcessingLogText.Append(string.Empty, "Первая запись");
        text = ProcessingLogText.Append(text, "Последняя запись");

        Assert.Equal($"Первая запись{Environment.NewLine}Последняя запись", text);
    }
}
