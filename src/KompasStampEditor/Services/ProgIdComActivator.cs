namespace KompasStampEditor.Services;

public sealed class ProgIdComActivator : IComActivator
{
    public object Create(string progId)
    {
        var type = Type.GetTypeFromProgID(progId, throwOnError: true)
            ?? throw new InvalidOperationException($"COM ProgID {progId} не зарегистрирован.");

        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Не удалось создать COM ProgID {progId}.");
    }
}

