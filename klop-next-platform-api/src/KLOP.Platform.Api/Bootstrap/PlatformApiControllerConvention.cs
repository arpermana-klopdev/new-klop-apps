using KLOP.Platform.Api.Controllers;
using KLOP.Platform.Api.Endpoints.Authentication;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace KLOP.Platform.Api.Bootstrap;

public sealed class PlatformApiControllerConvention(
    bool developmentTermsBypassEnabled,
    bool platformLegalDocumentAdministrationEnabled) : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        var legalDocuments = application.Controllers
            .SingleOrDefault(controller => controller.ControllerName == "PlatformLegalDocuments");
        if (!platformLegalDocumentAdministrationEnabled)
        {
            if (legalDocuments is not null)
                application.Controllers.Remove(legalDocuments);
        }

        var authentication = application.Controllers
            .SingleOrDefault(controller => controller.ControllerName == "Authentication");
        if (authentication is null)
            return;

        var selectedActionName = developmentTermsBypassEnabled
            ? nameof(AuthenticationController.RegisterDirect)
            : nameof(AuthenticationController.RegisterTermsRequired);
        var unselectedActionName = developmentTermsBypassEnabled
            ? nameof(AuthenticationController.RegisterTermsRequired)
            : nameof(AuthenticationController.RegisterDirect);
        var selectedAction = authentication.Actions
            .SingleOrDefault(action => action.ActionName == selectedActionName);
        var unselectedAction = authentication.Actions
            .SingleOrDefault(action => action.ActionName == unselectedActionName);
        if (unselectedAction is not null)
            authentication.Actions.Remove(unselectedAction);
        if (selectedAction is not null)
        {
            foreach (var selector in selectedAction.Selectors)
            {
                if (selector.AttributeRouteModel is { } route)
                    route.Template = "register";
            }
        }
    }
}
