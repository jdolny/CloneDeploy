using System.Diagnostics;
using System.Text;

namespace CloneDeploy_Agent.Linux;

internal static class LinuxTools
{
    internal sealed class ToolExitException(int code, string output) : IOException($"Tool exited with {code}.")
    {
        public int Code => code;
        public string Output => output;
    }

    public static async Task<string> RunAsync(string path, CancellationToken ct, params string[] args)
        => await ExecuteAsync(path, args, false, ct, TimeSpan.FromSeconds(60));

    public static Task<string> PackageAsync(string path, string[] args, bool transaction, CancellationToken ct) =>
        ExecuteAsync(path, args, transaction, ct, Timeout.InfiniteTimeSpan);

    private static async Task<string> ExecuteAsync(string path, string[] args, bool transaction, CancellationToken ct, TimeSpan timeout)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["LC_ALL"] = "C";
        start.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        start.Environment["NEEDRESTART_MODE"] = "l";
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {path}.");
        process.StandardInput.Close();
        // Once a package transaction starts, let the manager release its own locks.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(transaction ? CancellationToken.None : ct);
        deadline.CancelAfter(timeout);
        try
        {
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
            var output = new StringBuilder();
            var buffer = new char[4096];
            int n;
            while ((n = await process.StandardOutput.ReadAsync(buffer.AsMemory(), deadline.Token)) > 0)
            {
                if (transaction) continue;
                if (output.Length + n > 12 * 1024 * 1024) throw new IOException("Tool output too large.");
                output.Append(buffer, 0, n);
            }
            await process.WaitForExitAsync(deadline.Token);
            await errors;
            if (process.ExitCode != 0) throw new ToolExitException(process.ExitCode, output.ToString());
            ct.ThrowIfCancellationRequested();
            return output.ToString();
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
