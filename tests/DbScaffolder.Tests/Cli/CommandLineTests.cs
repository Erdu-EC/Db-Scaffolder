using DbScaffolder.Cli;

namespace DbScaffolder.Tests.Cli;

[Category("Unit")]
internal sealed class CommandLineTests
{
    [Test]
    [Arguments("extract", Command.Extract)]
    [Arguments("CHECK", Command.Check)]
    [Arguments("plan", Command.Plan)]
    [Arguments("scaffold", Command.Scaffold)]
    [Arguments("sync", Command.Sync)]
    public async Task Parse_ReadsCommandAndManifest_ReturnsExpectedResult(string command, Command expected)
    {
        var commandLine = CommandLine.Parse([command, "-m", "schema.manifest.json"]);

        await Assert.That(commandLine).IsEqualTo(new CommandLine(expected, "schema.manifest.json"));
    }

    [Test]
    public async Task Parse_ManifestIsOmitted_UsesManifestInCurrentDirectory()
    {
        var commandLine = CommandLine.Parse(["extract"]);

        await Assert.That(commandLine).IsEqualTo(new CommandLine(Command.Extract, "database.manifest.json"));
    }

    [Test]
    [Arguments("always", ColorMode.Always)]
    [Arguments("NEVER", ColorMode.Never)]
    [Arguments("auto", ColorMode.Auto)]
    public async Task Parse_ReadsColorMode_ProducesExpectedResult(string value, ColorMode expected)
    {
        var commandLine = CommandLine.Parse(["check", "-m", "m.json", "--color", value]);

        await Assert.That(commandLine!.Color).IsEqualTo(expected);
    }

    [Test]
    public async Task Parse_ColorDefaultsToAuto_ProducesExpectedResult()
    {
        await Assert.That(CommandLine.Parse(["check", "-m", "m.json"])!.Color).IsEqualTo(ColorMode.Auto);
    }

    [Test]
    public async Task Parse_HelpReturnsNull_ThrowsOrReportsExpectedFailure()
    {
        await Assert.That(CommandLine.Parse([])).IsNull();
        await Assert.That(CommandLine.Parse(["extract", "--help"])).IsNull();
    }

    [Test]
    public async Task Usage_DistinguishesReadOnlyAndWritingCommands_ReturnsExpectedResult()
    {
        await Assert.That(CommandLine.Usage).Contains("Preview selected database objects");
        await Assert.That(CommandLine.Usage).Contains("Does not write files");
        await Assert.That(CommandLine.Usage).Contains("Generate and synchronize DDL and seed scripts");
        await Assert.That(CommandLine.Usage).Contains("Regenerate EF Core entities and DbContexts");
        await Assert.That(CommandLine.Usage).Contains("Run scaffold, then generate and synchronize the DDL and seed scripts");
    }

    [Test]
    [Arguments("generate", "--manifest", "m.json")]
    [Arguments("extract", "--manifest")]
    [Arguments("extract", "--manifest", "m.json", "--schema", "custom.json")]
    [Arguments("extract", "--manifest", "m.json", "--force")]
    [Arguments("extract", "--manifest", "m.json", "--color", "rainbow")]
    [Arguments("extract", "--manifest", "m.json", "--color")]
    public async Task Parse_RejectsInvalidArguments_ThrowsOrReportsExpectedFailure(params string[] args)
    {
        await Assert.That(() => CommandLine.Parse(args)).Throws<ArgumentException>();
    }
}
