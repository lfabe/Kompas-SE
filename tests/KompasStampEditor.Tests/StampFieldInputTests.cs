using KompasStampEditor.Models;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldInputTests
{
    [Fact]
    public void Apply_FirstSelectionLeavesDateEmpty()
    {
        var developer = new StampFieldInput(StampFieldCatalog.Get("Разработал"));
        var organization = new StampFieldInput(StampFieldCatalog.Get("Организация"));

        Assert.Equal(string.Empty, developer.DateValue);
        Assert.Equal(string.Empty, organization.DateValue);

        developer.Apply = true;
        organization.Apply = true;

        Assert.Equal(string.Empty, developer.DateValue);
        Assert.Equal(string.Empty, organization.DateValue);
    }
}
