using KLOP.Platform.Api.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace KLOP.Platform.Api.Bootstrap;

public static class ControllerEndpointMetadata
{
    public static void AddPlatformControllerMetadata(this IEndpointConventionBuilder endpoints)
    {
        endpoints.Add(endpointBuilder =>
        {
            if (endpointBuilder is RouteEndpointBuilder route &&
                string.Equals(route.RoutePattern.RawText?.Trim('/'),
                    "api/v1/platform/legal-documents", StringComparison.Ordinal))
            {
                route.Metadata.Add(new AcceptsRequestAttribute(
                    typeof(IFormCollection), "multipart/form-data"));
            }
        });
    }
}
