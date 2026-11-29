namespace DbScaffolder.Cli;

internal enum ColorMode
{
    Auto,
    Always,
    Never
}

/// <summary>
/// Colores ANSI para la consola. Desactivado, devuelve el texto tal cual (salida redirigida, <c>NO_COLOR</c>).
/// </summary>
internal sealed class ConsoleStyle
{
    private const string Reset = "\e[0m";

    public static ConsoleStyle None { get; } = new(enabled: false);

    private ConsoleStyle(bool enabled)
    {
        Enabled = enabled;
    }

    public bool Enabled { get; }

    /// <param name="isRedirected">La salida va a un archivo o a otro proceso, no a una terminal.</param>
    /// <param name="environment">Lee una variable de entorno (inyectable para las pruebas).</param>
    public static ConsoleStyle Create(
        ColorMode mode,
        bool isRedirected,
        Func<string, string?> environment,
        bool isWindows)
    {
        switch (mode)
        {
            case ColorMode.Always:
                return new ConsoleStyle(enabled: true);
            case ColorMode.Never:
                return None;
        }

        // https://no-color.org: cualquier valor no vacío desactiva el color.
        if (isRedirected
            || !string.IsNullOrEmpty(environment("NO_COLOR"))
            || string.Equals(environment("TERM"), "dumb", StringComparison.OrdinalIgnoreCase))
        {
            return None;
        }

        // El conhost clásico de Windows no interpreta ANSI y .NET no lo habilita: solo se colorea cuando el
        // terminal lo declara (Windows Terminal, ConEmu, ANSICON, VS Code, TERM).
        if (isWindows
            && string.IsNullOrEmpty(environment("WT_SESSION"))
            && string.IsNullOrEmpty(environment("ANSICON"))
            && !string.Equals(environment("ConEmuANSI"), "ON", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(environment("TERM_PROGRAM"))
            && string.IsNullOrEmpty(environment("TERM")))
        {
            return None;
        }

        return new ConsoleStyle(enabled: true);
    }

    public string Green(string text)
    {
        return Wrap("32", text);
    }

    public string Yellow(string text)
    {
        return Wrap("33", text);
    }

    public string Red(string text)
    {
        return Wrap("31", text);
    }

    public string Dim(string text)
    {
        return Wrap("2", text);
    }

    private string Wrap(string code, string text)
    {
        return Enabled ? $"\e[{code}m{text}{Reset}" : text;
    }
}
