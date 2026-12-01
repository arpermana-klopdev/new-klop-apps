using KLOP.Platform.Application;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc;

namespace KLOP.Platform.Api.Endpoints.SystemConfiguration;

public sealed record SystemConfigurationAccessResponse(
    bool CanRead,
    bool CanCreateRequest,
    bool CanEditRequest,
    bool CanSubmit,
    bool CanCancel,
    bool CanApprove,
    bool CanApply,
    bool CanReadHistory);

public static class SystemConfigurationHandlers
{
    public static async Task<IResult> Permissions(
        HttpContext context, [FromServices] IPlatformPermissionRepository repository,
        CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return ApiHelpers.Error(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Login required.");
        var effective = await repository.GetPlatformPermissions(
            identity.Value.UserId, identity.Value.SessionId, cancellationToken);
        return ApiHelpers.Success(context, new SystemConfigurationAccessResponse(
            effective.Contains(SystemConfigurationPermissions.Read, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.RequestCreate, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.RequestEdit, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.Submit, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.Cancel, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.Approve, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.Apply, StringComparer.Ordinal),
            effective.Contains(SystemConfigurationPermissions.History, StringComparer.Ordinal)));
    }

    public static async Task<IResult> Catalog(
        HttpContext context, [FromServices] SystemConfigurationService service, CancellationToken cancellationToken,
        string? category = null, int pageNumber = 1, int pageSize = 25) =>
        await Read(context, async identity => await service.Catalog(category, pageNumber, pageSize,
            identity.UserId, identity.SessionId, cancellationToken));

    public static async Task<IResult> Requests(
        HttpContext context, [FromServices] SystemConfigurationService service, CancellationToken cancellationToken,
        string status = "ALL", int pageNumber = 1, int pageSize = 25) =>
        await Read(context, async identity => await service.Requests(status, pageNumber, pageSize,
            identity.UserId, identity.SessionId, cancellationToken));

    public static async Task<IResult> Approvals(
        HttpContext context, [FromServices] SystemConfigurationService service, CancellationToken cancellationToken,
        int pageNumber = 1, int pageSize = 25) =>
        await Read(context, async identity => await service.Approvals(pageNumber, pageSize,
            identity.UserId, identity.SessionId, cancellationToken));

    public static async Task<IResult> History(
        HttpContext context, [FromServices] SystemConfigurationService service, CancellationToken cancellationToken,
        int pageNumber = 1, int pageSize = 25) =>
        await Read(context, async identity => await service.History(pageNumber, pageSize,
            identity.UserId, identity.SessionId, cancellationToken));

    public static async Task<IResult> CreateDraft(
        SystemConfigurationDraftRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Mutate(context, identity => service.CreateDraft(request, identity.UserId, identity.SessionId,
            ApiHelpers.Metadata(context), cancellationToken));

    public static async Task<IResult> UpdateDraft(
        Guid requestId, SystemConfigurationDraftUpdate request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Mutate(context, identity => service.UpdateDraft(requestId, request, identity.UserId,
            identity.SessionId, ApiHelpers.Metadata(context), cancellationToken));

    public static async Task<IResult> Submit(
        Guid requestId, SystemConfigurationTransitionRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Transition(requestId, "SUBMIT", new SystemConfigurationDecisionRequest("SUBMIT",
            request.RequestConcurrencyVersion), context, service, cancellationToken);

    public static async Task<IResult> Decide(
        Guid requestId, SystemConfigurationDecisionRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Transition(requestId, "APPROVAL", request, context, service, cancellationToken);

    public static async Task<IResult> Cancel(
        Guid requestId, SystemConfigurationTransitionRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Transition(requestId, "CANCEL", new SystemConfigurationDecisionRequest("CANCEL",
            request.RequestConcurrencyVersion), context, service, cancellationToken);

    public static async Task<IResult> Apply(
        Guid requestId, SystemConfigurationTransitionRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Mutate(context, identity => service.Apply(requestId, request, identity.UserId,
            identity.SessionId, ApiHelpers.Metadata(context), cancellationToken));

    private static async Task<IResult> Transition(
        Guid requestId, string action, SystemConfigurationDecisionRequest request, HttpContext context,
        [FromServices] SystemConfigurationService service, CancellationToken cancellationToken) =>
        await Mutate(context, identity => service.Transition(requestId, action, request, identity.UserId,
            identity.SessionId, ApiHelpers.Metadata(context), cancellationToken));

    private static async Task<IResult> Read<T>(
        HttpContext context, Func<(long UserId, Guid SessionId), Task<T>> action)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return ApiHelpers.Error(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Login required.");
        try
        {
            return ApiHelpers.Success(context, await action(identity.Value));
        }
        catch (ArgumentException)
        {
            return ApiHelpers.Error(context, StatusCodes.Status400BadRequest,
                "INVALID_CONFIGURATION_QUERY", "The configuration query is invalid.");
        }
        catch (SqlException exception) when (exception.Number == 52332 || exception.Number is >= 53590 and <= 53599)
        {
            return ApiHelpers.Error(context, StatusCodes.Status403Forbidden,
                "CONFIGURATION_ACCESS_DENIED", "Configuration access is not available.");
        }
    }

    private static async Task<IResult> Mutate(
        HttpContext context, Func<(long UserId, Guid SessionId), Task<SystemConfigurationDraftResult>> action)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return ApiHelpers.Error(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Login required.");
        try
        {
            return ApiHelpers.Success(context, await action(identity.Value));
        }
        catch (ArgumentException)
        {
            return ApiHelpers.Error(context, StatusCodes.Status400BadRequest,
                "INVALID_CONFIGURATION_REQUEST", "The configuration request is invalid.");
        }
        catch (SqlException exception) when (exception.Number == 52332 || exception.Number is >= 53590 and <= 53599)
        {
            var statusCode = exception.Number == 52332
                ? StatusCodes.Status403Forbidden
                : StatusCodes.Status409Conflict;
            return ApiHelpers.Error(context, statusCode,
                exception.Number == 52332 ? "CONFIGURATION_ACCESS_DENIED" : "CONFIGURATION_CHANGE_REJECTED",
                exception.Number == 52332
                    ? "Configuration access is not available."
                    : "The configuration change conflicts with current policy or data.");
        }
    }
}
