using KLOP.Platform.Api.Endpoints.Legal;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/public/legal/terms")]
[AllowAnonymous]
[Tags("Public Legal Documents")]
public sealed class PublicLegalTermsController(LegalTermsService service) : ControllerBase
{
    [HttpGet("current")]
    [EndpointSummary("Get current published Terms and Conditions for registration")]
    [ProducesResponseType(typeof(ApiEnvelope<LegalTermsMetadata>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Current(
        [FromQuery] string? registrationType,
        CancellationToken cancellationToken) =>
        PublicLegalHandlers.Current(registrationType, HttpContext, service, cancellationToken);

    [HttpGet("{documentVersionId:guid}/file")]
    [EndpointSummary("Get a published Terms and Conditions PDF")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> File(
        [FromRoute] Guid documentVersionId,
        CancellationToken cancellationToken) =>
        PublicLegalHandlers.File(documentVersionId, HttpContext, service, cancellationToken);
}
