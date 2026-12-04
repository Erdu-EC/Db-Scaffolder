namespace DbScaffolder.Common;

internal sealed class ConfigurationException(string message, Exception? innerException = null)
    : Exception(message, innerException);
