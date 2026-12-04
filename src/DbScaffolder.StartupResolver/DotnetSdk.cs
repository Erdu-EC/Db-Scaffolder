using System.Diagnostics;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

internal static class DotnetSdk
{
    public static string Run(string workingDirectory, params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)
                ?? throw new ConfigurationException("Could not start the .NET SDK process.");
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            var output = outputTask.GetAwaiter().GetResult();
            var error = errorTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
            {
                throw new ConfigurationException(
                    $"The .NET SDK command '{string.Join(" ", arguments)}' failed: {error}{output}");
            }

            return output;
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new ConfigurationException(
                $"Could not run the .NET SDK to build or inspect the startup project: {exception.Message}",
                exception);
        }
    }
}
