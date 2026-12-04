using DbScaffolder.Common;

namespace DbScaffolder.Cli;

internal sealed record ExitFailure(ExitCode ExitCode, string Message, string? Detail = null);

internal static class ExceptionTranslator
{
    public static ExitFailure Translate(Exception exception)
    {
        switch (exception)
        {
            case ScaffoldException scaffold:
                return new ExitFailure(scaffold.ExitCode, scaffold.Message);
            case EfScaffoldException scaffold:
                return new ExitFailure(ExitCode.ExternalToolError, scaffold.Message);
            case OperationCanceledException:
                return new ExitFailure(ExitCode.DatabaseError, "cancelled.");
            default:
                return new ExitFailure(
                    ExitCode.UnexpectedError,
                    $"unexpected error ({exception.GetType().Name}): {exception.Message}",
                    exception.StackTrace);
        }
    }
}
