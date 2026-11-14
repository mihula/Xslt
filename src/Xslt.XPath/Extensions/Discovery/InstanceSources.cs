namespace Xslt.XPath.Extensions.Discovery;

/// <summary>How an instance method gets its object at call time: always host supplied (a provider lookup or a host factory).</summary>
internal static class InstanceSources
{
    public static Func<ExtensionContext, object> FromProvider(Type type) => ec =>
        ec.GetService(type) ?? throw new XPathDynamicException(ExtensionErrorCodes.InstanceUnavailable,
            $"No instance of {type.FullName} is available: the host must supply one through a service provider (XsltTransformation.ServiceProvider or the Services of the builder) or register an instance");

    public static Func<ExtensionContext, object> FromFactory(Func<IServiceProvider?, object> factory, ExtensionLifetime lifetime, Type type)
    {
        switch (lifetime)
        {
            case ExtensionLifetime.Singleton:
            {
                object? value = null;
                var gate = new object();
                return ec =>
                {
                    var v = Volatile.Read(ref value);
                    if (v != null) return v;
                    lock (gate) return value ??= Make(factory, ec.SetServices, type);
                };
            }
            case ExtensionLifetime.PerTransformation:
            {
                var key = new object();
                return ec => ec.PerTransformation(key, () => Make(factory, ec.Services, type)) ?? Make(factory, ec.Services, type);
            }
            case ExtensionLifetime.PerCall:
                return ec => Make(factory, ec.Services, type);
            default:
                throw new ArgumentOutOfRangeException(nameof(lifetime));
        }
    }

    private static object Make(Func<IServiceProvider?, object> factory, IServiceProvider? services, Type type) =>
        factory(services) ?? throw new XPathDynamicException(ExtensionErrorCodes.InstanceUnavailable, $"The factory for {type.FullName} returned null");
}
