namespace Cowlook.Core.Diagnostics;

/// <summary>One connection in the trace. Whoever writes leaves out passwords, the content of messages and what somebody searched for.</summary>
public interface ITraceWriter
{
    void WriteClient(string line);

    void WriteServer(string line);
}
