using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Cowlook.Server.Http;

/// <summary>Removes the development controllers before routes are built, so their paths are simply unknown.</summary>
internal sealed class WithoutDevelopmentControllers : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers
            .Where(controller => controller.Attributes.OfType<DevelopmentOnlyAttribute>().Any()).ToArray())
        {
            application.Controllers.Remove(controller);
        }
    }
}
