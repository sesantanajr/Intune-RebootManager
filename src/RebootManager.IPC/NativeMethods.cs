using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RebootManager.IPC;

internal static class NativeMethods
{
    internal const uint PipeAccessDuplex = 0x3;
    internal const uint FileFlagOverlapped = 0x4000_0000;
    internal const uint FileFlagFirstPipeInstance = 0x0008_0000;
    internal const uint PipeRejectRemoteClients = 0x8;
    internal const uint PipeUnlimitedInstances = 255;

    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateNamedPipeW")]
    internal static extern SafePipeHandle CreateNamedPipe(
        string name, uint openMode, uint pipeMode, uint maxInstances, uint outBufferSize, uint inBufferSize, uint defaultTimeout, ref SecurityAttributes security);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DisconnectNamedPipe(SafePipeHandle pipe);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out uint sessionId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetNamedPipeServerSessionId(SafePipeHandle pipe, out uint sessionId);
}
