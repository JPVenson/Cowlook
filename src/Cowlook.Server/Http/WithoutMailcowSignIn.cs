using Cowlook.Server.Controllers;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Cowlook.Server.Http;

/// <summary>Removes the sign-in through mailcow where no mailcow is configured. That happens in Development only.</summary>
internal sealed class WithoutMailcowSignIn : IApplicationModelConvention
{
    public void Apply(ApplicationModel application) => application.Controllers.Remove(
        application.Controllers.Single(controller => controller.ControllerType == typeof(MailcowSignInController)));
}
