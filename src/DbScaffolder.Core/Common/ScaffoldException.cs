namespace DbScaffolder.Common;

/// <summary>
/// Error esperado de la herramienta: se muestra el mensaje (sin stack) y el proceso sale con <see cref="ExitCode"/>.
/// Cualquier otra excepción es un defecto inesperado.
/// </summary>
internal abstract class ScaffoldException : Exception
{
    protected ScaffoldException(ExitCode exitCode, string message) : base(message)
    {
        ExitCode = exitCode;
    }

    protected ScaffoldException(ExitCode exitCode, string message, Exception innerException)
        : base(message, innerException)
    {
        ExitCode = exitCode;
    }

    public ExitCode ExitCode { get; }
}

/// <summary>
/// El manifiesto o lo que referencia (scaffold config, objetos declarados, semillas) es inválido. Sale con código 2.
/// </summary>
internal sealed class ConfigurationException : ScaffoldException
{
    public ConfigurationException(string message) : base(ExitCode.InvalidConfiguration, message)
    {
    }

    public ConfigurationException(string message, Exception innerException)
        : base(ExitCode.InvalidConfiguration, message, innerException)
    {
    }
}

/// <summary>
/// Fallo al hablar con la base de referencia o con lo que ella devuelve. Sale con código 3.
/// </summary>
internal sealed class DatabaseException : ScaffoldException
{
    public DatabaseException(string message) : base(ExitCode.DatabaseError, message)
    {
    }

    public DatabaseException(string message, Exception innerException)
        : base(ExitCode.DatabaseError, message, innerException)
    {
    }
}
