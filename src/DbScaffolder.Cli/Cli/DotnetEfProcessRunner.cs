using System.ComponentModel;
using System.Diagnostics;

namespace DbScaffolder.Cli;

internal sealed record DotnetEfProcessResult(int ExitCode, string StandardOutput, string StandardError);

internal interface IDotnetEfProcessRunner
{
    Task<DotnetEfProcessResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken);
}

internal sealed class DotnetEfProcessRunner : IDotnetEfProcessRunner
{
    public async Task<DotnetEfProcessResult> RunAsync(
        ProcessStartInfo startInfo,
        CancellationToken cancellationToken)
    {
        using var process = StartProcess(startInfo);
        var standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await standardOutput;
            await standardError;
            throw;
        }

        return new DotnetEfProcessResult(
            process.ExitCode,
            await standardOutput,
            await standardError);
    }

    private static Process StartProcess(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo)
                ?? throw new EfScaffoldException("Could not start dotnet ef.");
        }
        catch (Win32Exception exception)
        {
            throw new EfScaffoldException($"Could not run dotnet ef: {exception.Message}", exception);
        }
    }
}

internal sealed class EfScaffoldException(string message, Exception? innerException = null)
    : Exception(message, innerException);
