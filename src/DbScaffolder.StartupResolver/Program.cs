using DbScaffolder.Configuration;

if (args.Length != 2)
{
    Console.Error.WriteLine("Expected the startup project path and connection name.");
    return 2;
}

var originalOutput = Console.Out;
using var suppressedOutput = new StringWriter();
Console.SetOut(suppressedOutput);

try
{
    var connectionString = StartupProjectConfiguration.Resolve(args[0], args[1]);

    Console.SetOut(originalOutput);
    Console.WriteLine(connectionString);
    return 0;
}
catch (Exception exception)
{
    Console.SetOut(originalOutput);
    Console.Error.WriteLine(exception.Message);
    return 1;
}
