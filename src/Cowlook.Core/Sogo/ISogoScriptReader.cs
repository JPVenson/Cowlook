namespace Cowlook.Core.Sogo;

/// <summary>Reads the filters SOGo has written for the mail server.</summary>
public interface ISogoScriptReader
{
    /// <returns>Null if this is no script at all. What is not SOGo's in it comes as a filter with a text.</returns>
    SogoSettings? Read(ReadOnlyMemory<byte> script);
}
