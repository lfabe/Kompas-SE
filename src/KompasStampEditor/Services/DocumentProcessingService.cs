using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public sealed class DocumentProcessingService(IKompasGatewayFactory gatewayFactory)
{
    public Task<IReadOnlyList<ProcessingResult>> ProcessAsync(
        IReadOnlyList<string> files,
        IReadOnlyDictionary<string, string> stampValues,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(stampValues);

        if (files.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<ProcessingResult>>([]);
        }

        var completion = new TaskCompletionSource<IReadOnlyList<ProcessingResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() => ProcessOnStaThread(
            files,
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

    private void ProcessOnStaThread(
        IReadOnlyList<string> files,
        IReadOnlyDictionary<string, string> stampValues,
        IProgress<ProcessingProgress>? progress,
        CancellationToken cancellationToken,
        TaskCompletionSource<IReadOnlyList<ProcessingResult>> completion)
    {
        try
        {
            var results = new List<ProcessingResult>(files.Count);
            using (var gateway = gatewayFactory.Create())
            {
                for (var index = 0; index < files.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var filePath = files[index];
                    ProcessingResult result;
                    try
                    {
                        result = gateway.UpdateStamp(filePath, stampValues);
                    }
                    catch (Exception exception)
                    {
                        result = new(
                            filePath,
                            DocumentKindExtensions.FromPath(filePath),
                            false,
                            exception.Message);
                    }

                    results.Add(result);
                    progress?.Report(new(index + 1, files.Count, result));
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
