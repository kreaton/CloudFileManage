using System.Runtime.InteropServices;

namespace CloudFileManage;

/// <summary>
/// Stops Windows from going to sleep while a long transfer runs (the screen may still turn off).
/// Applies to the thread that creates it, which must stay alive until it is disposed.
/// </summary>
public sealed partial class KeepAwake : IDisposable
{
    private const uint EsContinuous = 0x8000_0000;
    private const uint EsSystemRequired = 0x0000_0001;

    public KeepAwake()
    {
        if (OperatingSystem.IsWindows())
        {
            SetThreadExecutionState(EsContinuous | EsSystemRequired);
        }
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            SetThreadExecutionState(EsContinuous);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
