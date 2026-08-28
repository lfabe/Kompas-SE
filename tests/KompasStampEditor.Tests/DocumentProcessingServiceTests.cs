using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class DocumentProcessingServiceTests
{
    [Fact]
    public async Task ProcessAsync_RunsGatewayOnStaThreadAndReportsProgress()
    {
        var gateway = new FakeGateway();
        var progressEvents = new List<ProcessingProgress>();
        var service = new DocumentProcessingService(new FakeGatewayFactory(gateway));

        var results = await service.ProcessAsync(
            [@"D:\a.cdw", @"D:\b.spw"],
            new Dictionary<string, string> { ["Разработал"] = "Иванов" },
            new InlineProgress<ProcessingProgress>(progressEvents.Add));

        Assert.Equal(2, results.Count);
        Assert.Equal(ApartmentState.STA, gateway.ApartmentState);
        Assert.Equal([1, 2], progressEvents.Select(item => item.Current));
        Assert.All(progressEvents, item => Assert.Equal(2, item.Total));
        Assert.True(gateway.Disposed);
    }

    [Fact]
    public async Task ProcessAsync_ConvertsPerFileExceptionAndContinues()
    {
        var gateway = new FakeGateway(@"D:\broken.cdw");
        var service = new DocumentProcessingService(new FakeGatewayFactory(gateway));

        var results = await service.ProcessAsync(
            [@"D:\broken.cdw", @"D:\good.frw"],
            new Dictionary<string, string> { ["Литера"] = "А" });

        Assert.False(results[0].Success);
        Assert.Contains("test failure", results[0].Message);
        Assert.True(results[1].Success);
        Assert.Equal(DocumentKind.Fragment, results[1].DocumentKind);
    }

    [Fact]
    public async Task ProcessAsync_DoesNotCreateGatewayForEmptyBatch()
    {
        var factory = new FakeGatewayFactory(new FakeGateway());
        var service = new DocumentProcessingService(factory);

        var results = await service.ProcessAsync([], new Dictionary<string, string>());

        Assert.Empty(results);
        Assert.Equal(0, factory.CreateCount);
    }

    [Fact]
    public async Task ProcessAsync_PropagatesGatewayDisposeFailure()
    {
        var gateway = new FakeGateway
        {
            DisposeException = new InvalidOperationException("silent state restore failed"),
        };
        var service = new DocumentProcessingService(new FakeGatewayFactory(gateway));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ProcessAsync(
            [@"D:\drawing.cdw"],
            new Dictionary<string, string> { ["Литера"] = "А" }));

        Assert.Equal("silent state restore failed", exception.Message);
    }

    private sealed class InlineProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }

    private sealed class FakeGatewayFactory(FakeGateway gateway) : IKompasGatewayFactory
    {
        public int CreateCount { get; private set; }

        public IKompasGateway Create()
        {
            CreateCount++;
            return gateway;
        }
    }

    private sealed class FakeGateway(string? pathToThrow = null) : IKompasGateway
    {
        public ApartmentState ApartmentState { get; private set; }

        public bool Disposed { get; private set; }

        public Exception? DisposeException { get; init; }

        public ProcessingResult UpdateStamp(string filePath, IReadOnlyDictionary<string, string> stampValues)
        {
            ApartmentState = Thread.CurrentThread.GetApartmentState();
            if (string.Equals(filePath, pathToThrow, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("test failure");
            }

            return new(filePath, DocumentKindExtensions.FromPath(filePath), true, "Успешно обновлено");
        }

        public void Dispose()
        {
            Disposed = true;
            if (DisposeException is not null)
            {
                throw DisposeException;
            }
        }
    }
}
