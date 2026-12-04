namespace DbScaffolder.Cli;

internal enum Command
{
    Extract,
    Check,
    Plan,
    Scaffold,
    Sync
}

internal sealed record CommandLine(Command Command, string ManifestPath, ColorMode Color = ColorMode.Auto)
{
    public const string Usage = """
        Usage: DbScaffolder <command> [--manifest <path>]

        Commands:
          plan      Preview selected database objects and dependencies. Does not write files.
          check     Compare generated scripts with outputDir. Does not write files; exits 1 when they differ.
          extract   Generate and synchronize DDL and seed scripts in outputDir.
          scaffold  Regenerate EF Core entities and DbContexts using each manifest scaffold entry.
          sync      Run scaffold, then generate and synchronize the DDL and seed scripts.

        Options:
          -m, --manifest <path>   Path to database.manifest.json (default: ./database.manifest.json).
          --color <mode>          auto (default: only on a terminal, honors NO_COLOR), always or never.
          -h, --help              Show this help.

        Exit codes: 0 success, 1 check found differences, 2 invalid arguments or manifest, 3 database error,
              4 dotnet ef failed, 70 unexpected error.
        """;

    /// <summary>
    /// Devuelve <c>null</c> cuando se pidió la ayuda.
    /// </summary>
    public static CommandLine? Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args.Any(arg => arg is "-h" or "--help" or "/?"))
        {
            return null;
        }

        var command = args[0].ToLowerInvariant() switch
        {
            "extract" => Command.Extract,
            "check" => Command.Check,
            "plan" => Command.Plan,
            "scaffold" => Command.Scaffold,
            "sync" => Command.Sync,
            _ => throw new ArgumentException($"Unknown command '{args[0]}'.")
        };

        string? manifest = null;
        var color = ColorMode.Auto;

        for (var index = 1; index < args.Count; index++)
        {
            switch (args[index])
            {
                case "-m" or "--manifest" when index + 1 < args.Count:
                    manifest = args[++index];
                    break;
                case "--color" when index + 1 < args.Count:
                    color = args[++index].ToLowerInvariant() switch
                    {
                        "auto" => ColorMode.Auto,
                        "always" => ColorMode.Always,
                        "never" => ColorMode.Never,
                        _ => throw new ArgumentException($"Unknown color mode '{args[index]}': use auto, always or never.")
                    };
                    break;
                default:
                    throw new ArgumentException($"Unknown or incomplete option '{args[index]}'.");
            }
        }

        return new CommandLine(command, manifest ?? "database.manifest.json", color);
    }
}
