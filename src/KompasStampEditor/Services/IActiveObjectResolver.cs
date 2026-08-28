namespace KompasStampEditor.Services;

public interface IActiveObjectResolver
{
    object? TryGet(string progId);
}

