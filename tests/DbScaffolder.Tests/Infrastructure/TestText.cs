namespace DbScaffolder.Tests.Infrastructure;

internal static class TestText
{
    public static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}
