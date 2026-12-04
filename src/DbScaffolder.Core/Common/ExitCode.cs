namespace DbScaffolder.Common;

internal enum ExitCode
{
    Success = 0,

    DifferencesFound = 1,

    InvalidConfiguration = 2,

    DatabaseError = 3,

    /// <summary>
    /// Error al ejecutar una herramienta externa.
    /// </summary>
    ExternalToolError = 4,

    /// <summary>
    /// Error no previsto, es decir, un defecto de la herramienta (EX_SOFTWARE de sysexits).
    /// </summary>
    UnexpectedError = 70
}
