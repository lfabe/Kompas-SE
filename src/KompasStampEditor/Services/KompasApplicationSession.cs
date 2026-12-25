using System.Runtime.InteropServices;

namespace KompasStampEditor.Services;

internal sealed class KompasApplicationSession : IDisposable
{
    public const string ProgId = "KOMPAS.Application.5";

    // ksHideMessageYes (1) silently accepts rebuilds and changes to linked documents.
    private const int KsHideMessageNo = 2;

    private readonly object _api5;
    private readonly bool _ownsApplication;
    private readonly int _previousHideMessage;
    private bool _disposed;

    private KompasApplicationSession(
        object api5,
        object api7,
        bool ownsApplication,
        int previousHideMessage)
    {
        _api5 = api5;
        Api7 = api7;
        _ownsApplication = ownsApplication;
        _previousHideMessage = previousHideMessage;
    }

    public object Api7 { get; }

    public static KompasApplicationSession Connect(
        IActiveObjectResolver activeObjectResolver,
        IComActivator activator)
    {
        object? api5 = null;
        object? api7 = null;
        var ownsApplication = false;
        var previousHideMessage = 0;
        var messageStateRead = false;

        try
        {
            api5 = activeObjectResolver.TryGet(ProgId);
            if (api5 is null)
            {
                api5 = activator.Create(ProgId);
                ownsApplication = true;
            }

            api7 = ComDispatch.InvokeMethod(api5, "ksGetApplication7")
                ?? throw new InvalidOperationException("КОМПАС не предоставил интерфейс API7.");
            previousHideMessage = Convert.ToInt32(ComDispatch.GetProperty(api7, "HideMessage"));
            messageStateRead = true;
            ComDispatch.SetProperty(api7, "HideMessage", KsHideMessageNo);
            if (Convert.ToInt32(ComDispatch.GetProperty(api7, "HideMessage")) != KsHideMessageNo)
            {
                throw new InvalidOperationException("КОМПАС не включил режим без перестроения документов.");
            }

            return new(api5, api7, ownsApplication, previousHideMessage);
        }
        catch
        {
            CleanUpFailedConnection(api5, api7, ownsApplication, messageStateRead, previousHideMessage);
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            ComDispatch.SetProperty(Api7, "HideMessage", _previousHideMessage);
        }
        finally
        {
            try
            {
                if (_ownsApplication)
                {
                    ComDispatch.InvokeMethod(_api5, "Quit");
                }
            }
            finally
            {
                ReleaseComObject(Api7);
                ReleaseComObject(_api5);
            }
        }
    }

    private static void CleanUpFailedConnection(
        object? api5,
        object? api7,
        bool ownsApplication,
        bool messageStateRead,
        int previousHideMessage)
    {
        try
        {
            if (messageStateRead && api7 is not null)
            {
                ComDispatch.SetProperty(api7, "HideMessage", previousHideMessage);
            }
        }
        catch
        {
            // Preserve the original connection error.
        }
        finally
        {
            try
            {
                if (ownsApplication && api5 is not null)
                {
                    ComDispatch.InvokeMethod(api5, "Quit");
                }
            }
            catch
            {
                // Preserve the original connection error.
            }
            finally
            {
                ReleaseComObject(api7);
                ReleaseComObject(api5);
            }
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}

