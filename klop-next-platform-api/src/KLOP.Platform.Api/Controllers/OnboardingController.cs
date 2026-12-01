using KLOP.Platform.Api.Endpoints.Onboarding;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Controllers;

[ApiController]
[Route("api/v1/onboarding")]
[Authorize]
[Tags("Onboarding")]
public sealed class OnboardingController(OnboardingService service) : ControllerBase
{
    [HttpGet("me")]
    [EndpointSummary("Get the current user's registration and onboarding status")]
    [ProducesResponseType(typeof(ApiEnvelope<OnboardingApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> GetMine(CancellationToken cancellationToken) =>
        OnboardingHandlers.GetMine(HttpContext, service, cancellationToken);

    [HttpPut("personal/draft")]
    [EndpointSummary("Save the current user's Personal onboarding draft")]
    [ProducesResponseType(typeof(ApiEnvelope<OnboardingApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> SavePersonalDraft(
        [FromBody] PersonalOnboardingDraftRequest request,
        CancellationToken cancellationToken) =>
        OnboardingHandlers.SavePersonalDraft(request, HttpContext, service, cancellationToken);

    [HttpPut("organization/draft")]
    [EndpointSummary("Save the current user's Organization onboarding draft")]
    [ProducesResponseType(typeof(ApiEnvelope<OnboardingApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> SaveOrganizationDraft(
        [FromBody] OrganizationOnboardingDraftRequest request,
        CancellationToken cancellationToken) =>
        OnboardingHandlers.SaveOrganizationDraft(request, HttpContext, service, cancellationToken);

    [HttpGet("organization/requirements")]
    [EndpointSummary("Get database-driven Organization identity requirements")]
    [ProducesResponseType(typeof(ApiEnvelope<IReadOnlyList<OrganizationRequirementResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> GetOrganizationRequirements(CancellationToken cancellationToken) =>
        OnboardingHandlers.GetOrganizationRequirements(HttpContext, service, cancellationToken);

    [HttpPost("submit")]
    [EndpointSummary("Submit the current user's onboarding application")]
    [ProducesResponseType(typeof(ApiEnvelope<OnboardingApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Submit(
        [FromBody] OnboardingSubmitRequest request,
        CancellationToken cancellationToken) =>
        OnboardingHandlers.Submit(request, HttpContext, service, cancellationToken);

    [HttpGet("{applicationId:long}")]
    [EndpointSummary("Get an onboarding application owned by the current user")]
    [ProducesResponseType(typeof(ApiEnvelope<OnboardingApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> Get(
        [FromRoute] long applicationId,
        CancellationToken cancellationToken) =>
        OnboardingHandlers.Get(applicationId, HttpContext, service, cancellationToken);
}
