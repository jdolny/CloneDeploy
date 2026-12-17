using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using CloneDeploy_Agent.Contracts;
using Microsoft.Win32.SafeHandles;

namespace CloneDeploy_Agent.Linux;

// Spawn a separate process to acquire a controlling terminal. Never fork the managed agent.
internal sealed class LinuxPseudoTerminal : IDisposable
{
    private const int ReadWrite = 2, NoControllingTerminal = 0x100, NonBlocking = 0x800, CloseOnExec = 0x80000;
    private const int Interrupted = 4, WouldBlock = 11, IoError = 5;
    private const uint SetWindowSize = 0x5414;
    private readonly SafeFileHandle master;
    private readonly Process shell;
    private int closed;

    public LinuxPseudoTerminal()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        master = new SafeFileHandle(Require(posix_openpt(ReadWrite | NoControllingTerminal | NonBlocking | CloseOnExec)), true);
        try
        {
            Require(grantpt(master));
            Require(unlockpt(master));
            var name = new StringBuilder(128);
            if (ptsname_r(master, name, (nuint)name.Capacity) != 0) throw new IOException("Could not locate terminal.");
            Resize(100, 30);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "CloneDeploy-Agent.Linux"))
            {
                UseShellExecute = false, WorkingDirectory = "/root",
                ArgumentList = { "--terminal-child", name.ToString() }
            };
            start.Environment.Clear();
            start.Environment["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
            start.Environment["HOME"] = "/root";
            start.Environment["SHELL"] = "/bin/bash";
            start.Environment["USER"] = start.Environment["LOGNAME"] = "root";
            start.Environment["TERM"] = "xterm-256color";
            start.Environment["LANG"] = "C.UTF-8";
            shell = Process.Start(start) ?? throw new IOException("Terminal helper could not start.");
        }
        catch { master.Dispose(); throw; }
    }

    internal static int RunChild(string tty)
    {
        if (!tty.StartsWith("/dev/pts/", StringComparison.Ordinal) || tty.Length <= 9 ||
            !tty[9..].All(char.IsAsciiDigit) || setsid() < 0) return 1;
        // Opening the slave as a session leader gives the shell normal job control.
        var fd = open(tty, ReadWrite);
        if (fd < 0) return 1;
        try
        {
            if (isatty(fd) != 1) return 1;
            for (var i = 0; i < 3; i++) if (dup2(fd, i) < 0) return 1;
        }
        finally { if (fd > 2) close(fd); }
        string[] args = ["/bin/bash", "--noprofile", "--norc", "-i"];
        var argv = args.Select(Marshal.StringToCoTaskMemUTF8).Append(nint.Zero).ToArray();
        try { execv(args[0], argv); return 1; }
        finally { foreach (var arg in argv) Marshal.FreeCoTaskMem(arg); }
    }

    public async Task<int> ReadAsync(byte[] buffer, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var count = read(master, buffer, (nuint)buffer.Length);
            if (count >= 0) return (int)count;
            var error = Marshal.GetLastPInvokeError();
            if (error == IoError) return 0;
            if (error is not (Interrupted or WouldBlock)) throw new IOException("Terminal read failed.", new Win32Exception(error));
            await Task.Delay(15, ct);
        }
    }

    public async Task WriteAsync(byte[] data, CancellationToken ct)
    {
        while (data.Length > 0)
        {
            ct.ThrowIfCancellationRequested();
            var count = write(master, data, (nuint)data.Length);
            if (count == data.Length) return;
            if (count > 0) data = data[(int)count..];
            else if (Marshal.GetLastPInvokeError() is not (Interrupted or WouldBlock)) throw new IOException("Terminal write failed.");
            await Task.Delay(10, ct);
        }
    }

    public void Resize(int columns, int rows)
    {
        if (!AgentTerminalLimits.ValidSize(columns, rows)) throw new ArgumentOutOfRangeException(nameof(columns));
        var size = new WindowSize { Rows = (ushort)rows, Columns = (ushort)columns };
        Require(ioctl(master, SetWindowSize, ref size));
    }

    public Task WaitForExitAsync(CancellationToken ct) => shell.WaitForExitAsync(ct);

    public void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        try { if (!shell.HasExited) shell.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        finally { master.Dispose(); }
    }

    public void Dispose() { Close(); shell.Dispose(); }
    private static int Require(int result) => result >= 0 ? result :
        throw new IOException("Terminal initialization failed.", new Win32Exception(Marshal.GetLastPInvokeError()));
    [StructLayout(LayoutKind.Sequential)] private struct WindowSize { public ushort Rows, Columns, Width, Height; }
    [DllImport("libc", SetLastError = true)] private static extern int posix_openpt(int flags);
    [DllImport("libc", SetLastError = true)] private static extern int grantpt(SafeFileHandle fd);
    [DllImport("libc", SetLastError = true)] private static extern int unlockpt(SafeFileHandle fd);
    [DllImport("libc")] private static extern int ptsname_r(SafeFileHandle fd, StringBuilder name, nuint length);
    [DllImport("libc", SetLastError = true)] private static extern int ioctl(SafeFileHandle fd, nuint request, ref WindowSize size);
    [DllImport("libc", SetLastError = true)] private static extern nint read(SafeFileHandle fd, [Out] byte[] data, nuint length);
    [DllImport("libc", SetLastError = true)] private static extern nint write(SafeFileHandle fd, byte[] data, nuint length);
    [DllImport("libc")] private static extern int open(string path, int flags);
    [DllImport("libc")] private static extern int isatty(int fd);
    [DllImport("libc")] private static extern int setsid();
    [DllImport("libc")] private static extern int dup2(int fd, int output);
    [DllImport("libc")] private static extern int close(int fd);
    [DllImport("libc")] private static extern int execv(string path, nint[] argv);
}
