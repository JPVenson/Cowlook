using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Cowlook.Core.Mail;

namespace Cowlook.Integration.Tests;

/// <summary>Counts what is asked of the mail server, and remembers every connection.</summary>
internal sealed class CountingStores(IMailStoreFactory inner) : IMailStoreFactory
{
    private readonly ConcurrentQueue<string> _calls = new();

    public ConcurrentQueue<IMailStore> Created { get; } = new();

    public int CountCalls(string method) => _calls.Count(call => call == method);

    public IMailStore Create()
    {
        var store = inner.Create();
        Created.Enqueue(store);
        var proxy = DispatchProxy.Create<IMailStore, Proxy>();
        var target = (Proxy)(object)proxy;
        (target.Inner, target.Calls) = (store, _calls);
        return proxy;
    }

    [SuppressMessage("Performance", "CA1852", Justification = "The runtime derives from it.")]
    private class Proxy : DispatchProxy
    {
        public IMailStore? Inner { get; set; }
        public ConcurrentQueue<string>? Calls { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls!.Enqueue(targetMethod!.Name);
            return targetMethod.Invoke(Inner, args);
        }
    }
}
