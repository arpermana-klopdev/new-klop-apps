using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KLOP.Platform.Api;

public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
                continue;

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
                continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);
            if (!result.IsValid)
            {
                var errors = result.Errors
                    .GroupBy(error => error.PropertyName)
                    .ToDictionary(group => group.Key,
                        group => group.Select(error => error.ErrorMessage).Distinct().ToArray());
                context.Result = new ApiIResultActionResult(ApiHelpers.Error(context.HttpContext,
                    StatusCodes.Status400BadRequest, "VALIDATION_FAILED",
                    "One or more request fields are invalid.", errors));
                return;
            }
        }

        await next();
    }

    public static IActionResult InvalidModelState(ActionContext context)
    {
        var errors = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .ToDictionary(entry => entry.Key,
                _ => new[] { "The supplied value is invalid." });
        return new ApiIResultActionResult(ApiHelpers.Error(context.HttpContext,
            StatusCodes.Status400BadRequest, "VALIDATION_FAILED",
            "One or more request fields are invalid.", errors));
    }
}

public sealed class ApiIResultActionResult(IResult result) : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context) => result.ExecuteAsync(context.HttpContext);
}
