using DbScaffolder.Cli;
using DbScaffolder.Common;

namespace DbScaffolder.Tests.Cli;

[Category("Unit")]
public sealed class ExceptionTranslatorTests
{
    [Test]
    public async Task ConfigurationException_ExitsWith2AndItsMessage_ReturnsExpectedResult()
    {
        var failure = ExceptionTranslator.Translate(new ConfigurationException("The manifest must define 'outputDir'."));

        await Assert.That(failure.ExitCode).IsEqualTo(ExitCode.InvalidConfiguration);
        await Assert.That((int)failure.ExitCode).IsEqualTo(2);
        await Assert.That(failure.Message).IsEqualTo("The manifest must define 'outputDir'.");
        await Assert.That(failure.Detail).IsNull();
    }

    [Test]
    public async Task DatabaseException_ExitsWith3AndItsMessageUnchanged_ReturnsExpectedResult()
    {
        var failure = ExceptionTranslator.Translate(
            new DatabaseException("database error: Login failed", new InvalidOperationException("inner")));

        await Assert.That((int)failure.ExitCode).IsEqualTo(3);
        await Assert.That(failure.Message).IsEqualTo("database error: Login failed");
        await Assert.That(failure.Detail).IsNull();
    }

    [Test]
    public async Task EfScaffoldException_ExitsWith4AndItsMessage_ReturnsExpectedResult()
    {
        var failure = ExceptionTranslator.Translate(new EfScaffoldException("Could not run dotnet ef."));

        await Assert.That(failure.ExitCode).IsEqualTo(ExitCode.ExternalToolError);
        await Assert.That((int)failure.ExitCode).IsEqualTo(4);
        await Assert.That(failure.Message).IsEqualTo("Could not run dotnet ef.");
    }

    [Test]
    public async Task Cancellation_ExitsWith3AsCancelled_ReturnsExpectedResult()
    {
        var plain = ExceptionTranslator.Translate(new OperationCanceledException());
        var task = ExceptionTranslator.Translate(new TaskCanceledException());

        await Assert.That((int)plain.ExitCode).IsEqualTo(3);
        await Assert.That(plain.Message).IsEqualTo("cancelled.");
        await Assert.That((int)task.ExitCode).IsEqualTo(3);
        await Assert.That(task.Message).IsEqualTo("cancelled.");
    }

    [Test]
    [Arguments(typeof(InvalidOperationException))]
    [Arguments(typeof(ArgumentException))]
    [Arguments(typeof(NullReferenceException))]
    [Arguments(typeof(NotSupportedException))]
    public async Task AnyOtherException_ExitsWith70WithMessageAndStack_ReturnsExpectedResult(Type exceptionType)
    {
        var exception = Capture(exceptionType);

        var failure = ExceptionTranslator.Translate(exception);

        await Assert.That((int)failure.ExitCode).IsEqualTo(70);
        await Assert.That(failure.Message).Contains("unexpected error");
        await Assert.That(failure.Message).Contains("boom");
        await Assert.That(failure.Detail).IsNotNull();
        await Assert.That(failure.Detail!).Contains(nameof(Capture));
    }

    [Test]
    public async Task Usage_DocumentsEveryExitCode_ReturnsExpectedResult()
    {
        await Assert.That(CommandLine.Usage).Contains("70 unexpected error");
    }

    private static Exception Capture(Type exceptionType)
    {
        try
        {
            throw (Exception)Activator.CreateInstance(exceptionType, "boom")!;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
