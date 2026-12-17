using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class SignatureRasterTests
{
    [Theory]
    [InlineData(4, true, 1, 205, 60, 278)]
    [InlineData(3, false, 1, 415, 270, 278)]
    [InlineData(0, false, 3, 2518, 2373, 1170)]
    [InlineData(4, false, 9, 1885, 1740, 278)]
    public void SupportedFormatsUseVerifiedCoordinates(int format, bool vertical, int multiple, double right, double left, double top) =>
        Assert.Equal(left, SignatureRaster.GetLeft(format, vertical, multiple, 20, right, 60, top));

    [Theory]
    [InlineData(2, false, 4, 1677, 1532, 575)]
    [InlineData(2, true, 4, 589, 444, 1605)]
    public void ExtendedFormatAcceptsConfirmedTwoMillimetreDeviation(int format, bool vertical, int multiple, double right, double expected, double top) =>
        Assert.Equal(expected, SignatureRaster.GetLeft(format, vertical, multiple, 20, right, 60, top));

    [Fact]
    public void UnexpectedStampGeometryIsReportedAndRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetLeft(2, false, 4, 20, 1675, 55, 575));
        Assert.Contains("Bottom=55", ex.Message);
        Assert.Contains("A2×4", ex.Message);
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetLeft(2, false, 4, 20, 1678, 60, 575));
    }

    [Fact]
    public void WorkingA2x4RaisedFreeAreaDoesNotMoveSignatureCells()
    {
        var left = SignatureRaster.GetLeft(2, false, 4, 20, 1675, 538.5089303864, 575);
        Assert.Equal(1530d, left);
        var fit = SignatureRaster.Fit(left, 30, 150, 40);
        Assert.Equal(1537.5d, fit.X + fit.Width / 2, 8);
        Assert.Equal(32.5d, fit.Y + fit.Height / 2, 8);
    }

    [Theory]
    [InlineData(575, 575)]
    [InlineData(538.5089303864, 700)]
    public void InvalidFreeAreaStillFailsClosed(double bottom, double top) =>
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetLeft(2, false, 4, 20, 1675, bottom, top));

    [Fact]
    public void CenteredOversizedRasterBelongsToOneRoleOnly()
    {
        Assert.Equal("Разработал", SignatureRaster.CenteredRole(60, 53.1, 28.9, 28.8, 7.2));
        Assert.Equal("Проверил", SignatureRaster.CenteredRole(60, 60.3, 25.7, 14.4, 3.6));
        Assert.Null(SignatureRaster.CenteredRole(60, 60, 31, 2, 1));
        Assert.Null(SignatureRaster.CenteredRole(60, 45, 28, 45, 9));
    }

    [Fact]
    public void RevisionSignatureUsesFirstRowAboveHeader()
    {
        Assert.True(SignatureRaster.SupportsRole("Изм."));
        var fit = SignatureRaster.Fit(60, 40, 40, 10, 150);
        Assert.Equal(67.5d, fit.X + fit.Width / 2, 8);
        Assert.Equal(42.5d, fit.Y + fit.Height / 2, 8);
        Assert.Equal("Изм.", SignatureRaster.CenteredRole(60, fit.X, fit.Y, fit.Width, fit.Height));
        Assert.NotEqual("Разработал", SignatureRaster.CenteredRole(60, fit.X, fit.Y, fit.Width, fit.Height));
    }

    [Fact]
    public void UnsupportedFormatFailsClosed() =>
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetLeft(2, false, 8, 415, 60, 60, 575));

    [Fact]
    public void LargeImageFitsAndStaysCentered()
    {
        var fit = SignatureRaster.Fit(60, 30, 40, 20);
        Assert.Equal(9.2d, fit.Width, 8);
        Assert.Equal(4.6d, fit.Height, 8);
        Assert.Equal(62.9d, fit.X, 8);
        Assert.Equal(30.2d, fit.Y, 8);
    }

    [Theory]
    [InlineData(100, 14.4, 3.6)]
    [InlineData(85, 12.24, 3.06)]
    [InlineData(70, 10.08, 2.52)]
    [InlineData(10, 1.44, 0.36)]
    [InlineData(200, 28.8, 7.2)]
    [InlineData(300, 43.2, 10.8)]
    public void SmallNativeImageFitsCellIndependentlyOfDpi(int percent, double width, double height)
    {
        var fit = SignatureRaster.Fit(60, 30, 2, 0.5, percent);
        Assert.Equal(width, fit.Width, 8);
        Assert.Equal(height, fit.Height, 8);
        Assert.Equal(67.5d, fit.X + fit.Width / 2, 8);
        Assert.Equal(32.5d, fit.Y + fit.Height / 2, 8);
    }

    [Fact]
    public void SizeOptionDefaultsAndRejectsOutOfRange()
    {
        var values = new Dictionary<string, string>();
        Assert.Equal(100, SignatureRaster.GetSizePercent(values));
        values[SignatureRaster.SizePercentKey] = "85";
        Assert.Equal(85, SignatureRaster.GetSizePercent(values));
        values[SignatureRaster.SizeKeyFor("Разработал")] = "200";
        values[SignatureRaster.SizeKeyFor("Проверил")] = "10";
        Assert.Equal(200, SignatureRaster.GetSizePercent(values, "Разработал"));
        Assert.Equal(10, SignatureRaster.GetSizePercent(values, "Проверил"));
        Assert.Equal(85, SignatureRaster.GetSizePercent(values, "Утвердил"));
        values[SignatureRaster.SizeKeyFor("Разработал")] = "301";
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetSizePercent(values, "Разработал"));
        values[SignatureRaster.SizeKeyFor("Проверил")] = "9";
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetSizePercent(values, "Проверил"));
    }

    [Fact]
    public void VerticalOffsetMovesOnlyYAndKeepsRoleAtMaximumSize()
    {
        var fit = SignatureRaster.Fit(60, 40, 40, 10, 300, -2);
        Assert.Equal(67.5, fit.X + fit.Width / 2, 8);
        Assert.Equal(40.5, fit.Y + fit.Height / 2, 8);
        Assert.Equal("Изм.", SignatureRaster.CenteredRole(60, fit.X, fit.Y, fit.Width, fit.Height));
        var values = new Dictionary<string, string> { [SignatureRaster.OffsetKeyFor("Изм.")] = "1.7" };
        Assert.Equal(1.7, SignatureRaster.GetVerticalOffset(values, "Изм."));
        Assert.Equal(0, SignatureRaster.GetVerticalOffset(values, "Разработал"));
        values[SignatureRaster.OffsetKeyFor("Изм.")] = "2.5";
        Assert.Throws<InvalidOperationException>(() => SignatureRaster.GetVerticalOffset(values, "Изм."));
    }

    [Fact]
    public void OccupancyIncludesPartialIntersectionButNotTouchingAdjacentCell()
    {
        Assert.True(SignatureRaster.Overlaps(60, 30, 59, 31, 2, 1));
        Assert.False(SignatureRaster.Overlaps(60, 30, 61, 25, 12, 5));
    }
}
