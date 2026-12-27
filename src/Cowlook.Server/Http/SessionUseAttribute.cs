namespace Cowlook.Server.Http;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class SessionUseAttribute(SessionUse use) : Attribute
{
    public SessionUse Use { get; } = use;
}
