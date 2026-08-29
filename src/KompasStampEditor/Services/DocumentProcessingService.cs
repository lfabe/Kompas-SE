using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class DocumentProcessingService(IKompasGatewayFactory gatewayFactory)
{
    public Task<IReadOnlyList<ProcessingResult>> ProcessAsync(
        IReadOnlyList<DocumentProcessingItem> items,
        IReadOnlyDictionary<string, string> stampValues,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(stampValues);

        if (items.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<ProcessingResult>>([]);
        }

        var completion = new TaskCompletionSource<IReadOnlyList<ProcessingResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() => ProcessOnStaThread(
            items,
            stampValues,
            progress,
            cancellationToken,
            completion))
        {
            IsBackground = true,
            Name = "KOMPAS COM worker",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return completion.Task;
    }

    public Task<IReadOnlyList<ProcessingResult>> ProcessAsync(
        IReadOnlyList<string> files,
        IReadOnlyDictionary<string, string> stampValues,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        return ProcessAsync(
            files.Select(path => new DocumentProcessingItem(path, null)).ToArray(),
            stampValues,
            progress,
            cancellationToken);
    }

    private void ProcessOnStaThread(
        IReadOnlyList<DocumentProcessingItem> items,
        IReadOnlyDictionary<string, string> stampValues,
        IProgress<ProcessingProgress>? progress,
        CancellationToken cancellationToken,
        TaskCompletionSource<IReadOnlyList<ProcessingResult>> completion)
    {
        try
        {
            var results = new List<ProcessingResult>(items.Count);
            using (var gateway = gatewayFactory.Create())
            {
                for (var index = 0; index < items.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = items[index];
                    ProcessingResult result;
                    try
                    {
                        result = gateway.UpdateStamp(item.SourcePath, stampValues, item.PdfOutputPath);
                    }
                    catch (Exception exception)
                    {
                        result = ProcessingResult.StampFailure(
                            item.SourcePath,
                            DocumentKindExtensions.FromPath(item.SourcePath),
                            exception.Message);
                    }

                    results.Add(result);
                    progress?.Report(new(index + 1, items.Count, result));
                }
            }

            completion.TrySetResult(results);
        }
        catch (OperationCanceledException)
        {
            completion.TrySetCanceled(cancellationToken);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }
}
