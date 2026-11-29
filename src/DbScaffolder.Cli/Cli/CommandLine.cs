namespace DbScaffolder.Cli;

internal enum Command
{
    Extract,
    Check,
    Plan
}

internal sealed record CommandLine(Command Command, string ManifestPath, ColorMode Color = ColorMode.Auto)
{
    public const string Usage = """
        Usage: DbScaffolder <command> --manifest <path>

        Commands:
          extract   Generate the scripts into the manifest's outputDir (adds, updates and removes generated files).
          check     Regenerate in memory and compare with outputDir. Exit code 1 if they differ.
          plan      Show the objects that would be generated and why, without reading definitions or writing files.

        Options:
          -m, --manifest <path>   Path to schema.manifest.json.
          --color <mode>          auto (default: only on a terminal, honors NO_COLOR), always or never.
          -h, --help              Show this help.

        Exit codes: 0 ok, 1 check found differences, 2 invalid arguments or manifest, 3 database error,
              70 unexpected error.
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

        if (manifest is null)
        {
            throw new ArgumentException("The --manifest option is required.");
        }

        return new CommandLine(command, manifest, color);
    }
}
