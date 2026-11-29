using System.Globalization;
using DbScaffolder.Cli;
using DbScaffolder.Common;

namespace DbScaffolder;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // El DDL generado no debe depender de la cultura de la máquina.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        CommandLine? commandLine;

        try
        {
            commandLine = CommandLine.Parse(args);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
            Console.Error.WriteLine();
            Console.Error.WriteLine(CommandLine.Usage);
            return (int)ExitCode.InvalidConfiguration;
        }

        if (commandLine is null)
        {
            Console.WriteLine(CommandLine.Usage);
            return (int)ExitCode.Success;
        }

        var isWindows = OperatingSystem.IsWindows();
        var outputStyle = ConsoleStyle.Create(
            commandLine.Color, Console.IsOutputRedirected, Environment.GetEnvironmentVariable, isWindows);
        var errorStyle = ConsoleStyle.Create(
            commandLine.Color, Console.IsErrorRedirected, Environment.GetEnvironmentVariable, isWindows);

        try
        {
            return await new ScaffoldRunner(Console.Out, Console.Error, outputStyle, errorStyle)
                .RunAsync(commandLine, cancellation.Token);
        }
        catch (Exception exception)
        {
            var failure = ExceptionTranslator.Translate(exception);
            Console.Error.WriteLine($"{errorStyle.Red("error:")} {failure.Message}");

            if (failure.Detail is not null)
            {
                Console.Error.WriteLine(failure.Detail);
            }

            return (int)failure.ExitCode;
        }
    }
}
