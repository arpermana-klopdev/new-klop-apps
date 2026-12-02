using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using KLOP.Core.Application.Features.Documents;

namespace KLOP.Core.Api.Exceptions;

public sealed class ProblemDetailsExceptionHandler(
    ILogger<ProblemDetailsExceptionHandler> logger,
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is DocumentRequestException documentException)
        {
            httpContext.Response.StatusCode = documentException.StatusCode;
            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = documentException.StatusCode,
                    Title = documentException.StatusCode switch
                    {
                        StatusCodes.Status401Unauthorized => "Verified identity required.",
                        StatusCodes.Status404NotFound => "The document resource was not found.",
                        StatusCodes.Status409Conflict => "The request conflicts with current state.",
                        StatusCodes.Status422UnprocessableEntity => "The request is invalid.",
                        StatusCodes.Status503ServiceUnavailable => "Document management is unavailable.",
                        _ => "The document request could not be completed."
                    },
                    Extensions = { ["code"] = documentException.Code }
                }
            });
            return true;
        }

        logger.LogError(
            "Unhandled request failure. ExceptionType={ExceptionType}",
            exception.GetType().Name);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "The server could not complete the request.",
                Instance = null
            }
        });
        return true;
    }
}
