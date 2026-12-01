using KLOP.Platform.Api.Endpoints.Authentication;
using KLOP.Platform.Api.Controllers;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KLOP.Platform.Api.Endpoints.Authentication;

[ApiController]
[Route("api/v1/auth")]
[Tags("Authentication")]
public sealed class AuthenticationController(
    AuthenticationService service,
    IConfiguration configuration,
    IPlatformRuntimeSettings runtimeSettings) : ControllerBase
{
    [HttpGet("registration-policy")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Get effective public registration requirements")]
    [ProducesResponseType(typeof(ApiEnvelope<RegistrationPolicyResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public IResult RegistrationPolicy() =>
        AuthenticationHandlers.RegistrationPolicy(HttpContext, runtimeSettings);

    [HttpPost("register/terms-contract")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [AcceptsRequest(typeof(TermsRequiredRegistrationRequest))]
    [EndpointSummary("Register a local user")]
    [EndpointDescription("If accepted, email verification instructions are sent without disclosing account existence.")]
    [ProducesResponseType(typeof(ApiEnvelope<MessageResponse>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> RegisterTermsRequired(
        [FromBody] TermsRequiredRegistrationRequest request,
        CancellationToken cancellationToken) =>
        AuthenticationHandlers.RegisterTermsRequired(request, HttpContext, service, configuration, cancellationToken);

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [AcceptsRequest(typeof(DirectRegistrationRequest))]
    [EndpointSummary("Register a local user")]
    [EndpointDescription("If accepted, email verification instructions are sent without disclosing account existence.")]
    [ProducesResponseType(typeof(ApiEnvelope<MessageResponse>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<IResult> RegisterDirect(
        [FromBody] DirectRegistrationRequest request,
        CancellationToken cancellationToken) =>
        AuthenticationHandlers.RegisterDirect(request, HttpContext, service, configuration, cancellationToken);

    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Resend email verification instructions")]
    [ProducesResponseType(typeof(ApiEnvelope<MessageResponse>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public Task<IResult> ResendVerification(
        [FromBody] ResendVerificationRequest request,
        CancellationToken cancellationToken) =>
        AuthenticationHandlers.ResendVerification(request, HttpContext, service, cancellationToken);

    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Verify an email address")]
    [ProducesResponseType(typeof(ApiEnvelope<VerifiedResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public Task<IResult> VerifyEmail(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken) =>
        AuthenticationHandlers.VerifyEmail(request, HttpContext, service, cancellationToken);

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Log in")]
    [EndpointDescription("Returns an access token and sets the refresh cookie for an eligible account.")]
    [ProducesResponseType(typeof(ApiEnvelope<AccessResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public Task<IResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken) =>
        AuthenticationHandlers.Login(request, HttpContext, service, cancellationToken);

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Refresh an access token")]
    [EndpointDescription("Requires the refresh cookie and the configured Origin header; does not require a bearer token.")]
    [ProducesResponseType(typeof(ApiEnvelope<AccessResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public Task<IResult> Refresh(CancellationToken cancellationToken) =>
        AuthenticationHandlers.Refresh(HttpContext, service, runtimeSettings, cancellationToken);

    [HttpPost("logout")]
    [Authorize]
    [EndpointSummary("Log out the current session")]
    [ProducesResponseType(typeof(ApiEnvelope<LoggedOutResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public Task<IResult> Logout(CancellationToken cancellationToken) =>
        AuthenticationHandlers.Logout(HttpContext, service, cancellationToken);

    [HttpGet("me")]
    [Authorize]
    [EndpointSummary("Get the current user profile")]
    [ProducesResponseType(typeof(ApiEnvelope<Profile>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<IResult> Me(CancellationToken cancellationToken) =>
        AuthenticationHandlers.Me(HttpContext, service, cancellationToken);
}
