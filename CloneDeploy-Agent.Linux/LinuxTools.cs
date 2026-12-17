using System.Diagnostics;
using System.Text;

namespace CloneDeploy_Agent.Linux;

internal static class LinuxTools
{
    public static async Task<string> RunAsync(string path, CancellationToken ct, params string[] args)
    {
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["LC_ALL"] = "C";
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {path}.");
        process.StandardInput.Close();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
            var output = new StringBuilder();
            var buffer = new char[4096];
            int n;
            while ((n = await process.StandardOutput.ReadAsync(buffer.AsMemory(), deadline.Token)) > 0)
            {
                if (output.Length + n > 8 * 1024 * 1024) throw new IOException("Tool output too large.");
                output.Append(buffer, 0, n);
            }
            await process.WaitForExitAsync(deadline.Token);
            await errors;
            if (process.ExitCode != 0) throw new IOException($"{path} exited with {process.ExitCode}.");
            return output.ToString();
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
