namespace Cowlook.Core.Mail;

public interface IMailStoreFactory
{
    /// <summary>A connection that is not open yet.</summary>
    IMailStore Create();
}
