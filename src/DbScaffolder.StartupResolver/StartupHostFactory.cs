using System.Diagnostics;
using System.Reflection;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

internal static class StartupHostFactory
{
    private const BindingFlags FactoryBindingFlags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static IServiceProvider CreateServiceProvider(Assembly startupAssembly)
    {
        var entryPoint = startupAssembly.EntryPoint
            ?? throw new ConfigurationException(
                $"Startup assembly {startupAssembly.GetName().Name} has no entry point.");
        var programType = entryPoint.DeclaringType
            ?? throw new ConfigurationException(
                $"Startup assembly {startupAssembly.GetName().Name} has no entry point type.");

        var legacyFactory = FindFactory(programType, "BuildWebHost", "CreateWebHostBuilder", "CreateHostBuilder");

        if (legacyFactory is not null)
        {
            var result = legacyFactory.Invoke(null, [Array.Empty<string>()])
                ?? throw new ConfigurationException($"Startup factory {legacyFactory.Name} returned null.");
            var host = legacyFactory.Name == "BuildWebHost"
                ? result
                : result.GetType().GetMethod("Build", Type.EmptyTypes)?.Invoke(result, null);

            return GetServices(host)
                ?? throw new ConfigurationException(
                    $"Startup factory {legacyFactory.Name} did not create an IHost with services.");
        }

        return new HostingListener(entryPoint).CreateServiceProvider();
    }

    private static MethodInfo? FindFactory(Type programType, params string[] methodNames)
    {
        foreach (var methodName in methodNames)
        {
            var method = programType.GetMethods(FactoryBindingFlags)
                .FirstOrDefault(candidate =>
                    candidate.Name == methodName
                    && candidate.GetParameters() is [{ ParameterType: var parameterType }]
                    && parameterType == typeof(string[]));

            if (method is not null)
            {
                return method;
            }
        }

        return null;
    }

    private static IServiceProvider? GetServices(object? host)
    {
        return host?.GetType()
            .GetProperty("Services", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(host) as IServiceProvider;
    }

    private sealed class HostingListener : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private static readonly AsyncLocal<HostingListener?> Current = new();
        private readonly MethodInfo _entryPoint;
        private readonly TaskCompletionSource<object> _host = new();
        private IDisposable? _hostingSubscription;

        public HostingListener(MethodInfo entryPoint)
        {
            _entryPoint = entryPoint;
        }

        public IServiceProvider CreateServiceProvider()
        {
            using var subscription = DiagnosticListener.AllListeners.Subscribe(this);
            var thread = new Thread(RunEntryPoint)
            {
                IsBackground = true
            };
            thread.Start();

            try
            {
                var host = _host.Task.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
                return GetServices(host)
                    ?? throw new ConfigurationException("The startup project's host does not expose IServiceProvider.");
            }
            finally
            {
                _hostingSubscription?.Dispose();
            }
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (Current.Value == this && listener.Name == "Microsoft.Extensions.Hosting")
            {
                _hostingSubscription = listener.Subscribe(this);
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (Current.Value == this && value.Key == "HostBuilt")
            {
                _host.TrySetResult(value.Value
                    ?? throw new ConfigurationException("The startup project emitted an empty HostBuilt event."));
                throw CreateHostAbortedException();
            }
        }

        public void OnError(Exception error)
        {
            _host.TrySetException(error);
        }

        public void OnCompleted()
        {
            _hostingSubscription?.Dispose();
        }

        private void RunEntryPoint()
        {
            Current.Value = this;

            try
            {
                var parameters = _entryPoint.GetParameters();
                _entryPoint.Invoke(null, parameters.Length == 0 ? null : [Array.Empty<string>()]);
                _host.TrySetException(
                    new ConfigurationException("Startup project exited without building a host."));
            }
            catch (TargetInvocationException exception)
                when (exception.InnerException?.GetType().Name == "HostAbortedException")
            {
            }
            catch (TargetInvocationException exception)
            {
                _host.TrySetException(exception.InnerException ?? exception);
            }
            catch (Exception exception)
            {
                _host.TrySetException(exception);
            }
        }

        private static Exception CreateHostAbortedException()
        {
            var exceptionType = Type.GetType(
                "Microsoft.Extensions.Hosting.HostAbortedException, Microsoft.Extensions.Hosting.Abstractions",
                throwOnError: false);

            return exceptionType is null
                ? new HostAbortedException()
                : (Exception)Activator.CreateInstance(exceptionType)!;
        }

        private sealed class HostAbortedException : Exception;
    }
}
