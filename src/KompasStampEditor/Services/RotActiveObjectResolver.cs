using System.Runtime.InteropServices;

namespace KompasStampEditor.Services;

public sealed class RotActiveObjectResolver : IActiveObjectResolver
{
    private const int MonikerUnavailable = unchecked((int)0x800401E3);

    public object? TryGet(string progId)
    {
        Marshal.ThrowExceptionForHR(CLSIDFromProgIDEx(progId, out var classId));

        try
        {
            GetActiveObject(ref classId, IntPtr.Zero, out var instance);
            return instance;
        }
        catch (COMException exception) when (exception.HResult == MonikerUnavailable)
        {
            return null;
        }
    }

    [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
    private static extern int CLSIDFromProgIDEx(string progId, out Guid classId);

    [DllImport("oleaut32.dll", PreserveSig = false)]
    private static extern void GetActiveObject(
        ref Guid classId,
        IntPtr reserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object instance);
}

