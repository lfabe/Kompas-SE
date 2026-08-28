using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public interface IKompasGateway : IDisposable
{
    ProcessingResult UpdateStamp(string filePath, IReadOnlyDictionary<string, string> stampValues);
}

public interface IKompasGatewayFactory
{
    IKompasGateway Create();
}

