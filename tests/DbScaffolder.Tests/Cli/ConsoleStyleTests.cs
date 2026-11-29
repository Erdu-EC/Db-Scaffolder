using DbScaffolder.Cli;

namespace DbScaffolder.Tests.Cli;

[Category("Unit")]
public sealed class ConsoleStyleTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] variables)
    {
        return name => variables.Where(variable => variable.Name == name).Select(variable => variable.Value).FirstOrDefault();
    }

    [Test]
    public async Task Auto_ColorsATerminal_ProducesExpectedResult()
    {
        var style = ConsoleStyle.Create(ColorMode.Auto, isRedirected: false, Env(("TERM", "xterm")), isWindows: false);

        await Assert.That(style.Green("ok")).IsEqualTo("\e[32mok\e[0m");
        await Assert.That(style.Red("x")).IsEqualTo("\e[31mx\e[0m");
        await Assert.That(style.Yellow("x")).IsEqualTo("\e[33mx\e[0m");
    }

    [Test]
    public async Task Auto_DoesNotColorRedirectedOutput_ThrowsOrReportsExpectedFailure()
    {
        var style = ConsoleStyle.Create(ColorMode.Auto, isRedirected: true, Env(), isWindows: false);

        await Assert.That(style.Enabled).IsFalse();
        await Assert.That(style.Green("ok")).IsEqualTo("ok");
    }

    [Test]
    public async Task Auto_HonorsNoColorAndDumbTerminals_ProducesExpectedResult()
    {
        await Assert.That(ConsoleStyle.Create(ColorMode.Auto, false, Env(("NO_COLOR", "1")), false).Enabled).IsFalse();
        await Assert.That(ConsoleStyle.Create(ColorMode.Auto, false, Env(("TERM", "dumb")), false).Enabled).IsFalse();
    }

    [Test]
    public async Task Auto_OnWindowsNeedsATerminalThatDeclaresAnsiSupport_ReturnsExpectedResult()
    {
        await Assert.That(ConsoleStyle.Create(ColorMode.Auto, false, Env(), isWindows: true).Enabled).IsFalse();
        await Assert.That(ConsoleStyle.Create(ColorMode.Auto, false, Env(("WT_SESSION", "abc")), isWindows: true).Enabled).IsTrue();
    }

    [Test]
    public async Task EnvironmentModes_AlwaysAndNeverIgnoreTheEnvironment_PreservesExpectedState()
    {
        await Assert.That(ConsoleStyle.Create(ColorMode.Always, true, Env(("NO_COLOR", "1")), false).Enabled).IsTrue();
        await Assert.That(ConsoleStyle.Create(ColorMode.Never, false, Env(), false).Enabled).IsFalse();
    }
}
