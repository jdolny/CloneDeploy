using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CloneDeploy_Agent;

public static class PortalUpdate
{
    public static bool MatchesVersion(string executable, Version version)
    {
        var file = FileVersionInfo.GetVersionInfo(executable);
        return new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart) == version;
    }

    // Called by the detached updater after MSI has finished, including rollback.
    // The only input is a session number. Never pass a SYSTEM token or environment to the UI.
    internal static void Restore(uint session)
    {
        using var caller = WindowsIdentity.GetCurrent();
        if (!caller.IsSystem || session == 0) throw new UnauthorizedAccessException();
        var directory = Path.Combine(AppContext.BaseDirectory, "UI");
        var path = Path.Combine(directory, "CloneDeploy-Agent.UI.exe");
        if (!MatchesVersion(path, typeof(PortalUpdate).Assembly.GetName().Version!))
            throw new IOException("Installed portal and agent versions differ. Check for a pending reboot.");

        if (!WTSQueryUserToken(session, out var token)) throw new Win32Exception();
        using (token)
        {
            if (!CreateEnvironmentBlock(out var environment, token, false)) throw new Win32Exception();
            try
            {
                const uint unicodeEnvironment = 0x400;
                var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = @"winsta0\default" };
                var command = new StringBuilder($"\"{path}\" --tray");
                if (!CreateProcessAsUser(token, path, command, 0, 0, false, unicodeEnvironment,
                        environment, directory, ref startup, out var info)) throw new Win32Exception();
                CloseHandle(info.Thread);
                CloseHandle(info.Process);
            }
            finally { DestroyEnvironmentBlock(environment); }
        }
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint session, out SafeAccessTokenHandle token);
    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out nint environment, SafeAccessTokenHandle token, bool inherit);
    [DllImport("userenv.dll")]
    private static extern bool DestroyEnvironmentBlock(nint environment);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUser(SafeAccessTokenHandle token, string application, StringBuilder command,
        nint processAttributes, nint threadAttributes, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size; public string? Reserved, Desktop, Title; public uint X, Y, XSize, YSize, XCount, YCount, Fill, Flags;
        public short Show, ReservedSize; public nint ReservedPointer, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public nint Process, Thread; public uint ProcessId, ThreadId; }
}
