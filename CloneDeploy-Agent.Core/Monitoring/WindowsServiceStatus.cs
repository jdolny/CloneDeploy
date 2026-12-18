using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CloneDeploy_Agent.Monitoring;

internal static class WindowsServiceStatus
{
    // Query the SCM directly so the result does not depend on the system language.
    public static bool Running(string name)
    {
        const int connect = 1, queryStatus = 4, missing = 1060, running = 4;
        var manager = OpenSCManagerW(null, null, connect);
        if (manager == 0) throw new Win32Exception();
        try
        {
            var service = OpenServiceW(manager, name, queryStatus);
            if (service == 0)
            {
                if (Marshal.GetLastWin32Error() == missing) return false;
                throw new Win32Exception();
            }
            try
            {
                if (!QueryServiceStatus(service, out var status)) throw new Win32Exception();
                return status.State == running;
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint Type, State, Controls, ExitCode, ServiceExitCode, CheckPoint, WaitHint;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint OpenSCManagerW(string? machine, string? database, int access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint OpenServiceW(nint manager, string name, int access);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(nint service, out ServiceStatus status);
    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(nint handle);
}
