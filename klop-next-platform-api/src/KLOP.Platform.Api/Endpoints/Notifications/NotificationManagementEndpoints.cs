using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.Data.SqlClient;

namespace KLOP.Platform.Api.Endpoints.Notifications;

public sealed record CreateNotificationTemplateRequest(
    string TemplateCode, string DisplayName, string ChannelCode, string LocaleCode, string Subject, string Body);

public static class NotificationManagementHandlers
{
    public static async Task<IResult> Permissions(
        HttpContext context, NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return ApiHelpers.Error(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Login required.");
        return ApiHelpers.Success(context,
            await service.Permissions(identity.Value.UserId, identity.Value.SessionId, cancellationToken));
    }

    public static async Task<IResult> Templates(
        HttpContext context, NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        return ApiHelpers.Success(context,
            await service.Templates(identity.Value.UserId, identity.Value.SessionId, cancellationToken));
    }

    public static async Task<IResult> Template(
        Guid templateId, HttpContext context, NotificationManagementService service,
        CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        var result = await service.Template(templateId, identity.Value.UserId,
            identity.Value.SessionId, cancellationToken);
        return result is null
            ? ApiHelpers.Error(context, StatusCodes.Status404NotFound, "TEMPLATE_NOT_FOUND", "Template not found.")
            : ApiHelpers.Success(context, result);
    }

    public static async Task<IResult> CreateDraft(
        CreateNotificationTemplateRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        try
        {
            var result = await service.CreateDraft(request.TemplateCode, request.DisplayName,
                request.ChannelCode, request.LocaleCode, request.Subject, request.Body,
                identity.Value.UserId, identity.Value.SessionId, ApiHelpers.Metadata(context), cancellationToken);
            return ApiHelpers.Success(context, result, StatusCodes.Status201Created);
        }
        catch (ArgumentException exception)
        {
            return Invalid(context, exception.Message);
        }
        catch (SqlException exception) when (exception.Number == 53201)
        {
            return Conflict(context);
        }
    }

    public static async Task<IResult> UpdateDraft(
        Guid versionId, NotificationTemplateDraftRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        try
        {
            return ApiHelpers.Success(context, await service.UpdateDraft(versionId, request,
                identity.Value.UserId, identity.Value.SessionId, ApiHelpers.Metadata(context), cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return Invalid(context, exception.Message);
        }
        catch (SqlException exception) when (exception.Number == 53201)
        {
            return Conflict(context);
        }
    }

    public static async Task<IResult> Preview(
        Guid versionId, HttpContext context, NotificationManagementService service,
        CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        try
        {
            var preview = await service.Preview(versionId, identity.Value.UserId,
                identity.Value.SessionId, cancellationToken);
            return preview is null
                ? ApiHelpers.Error(context, StatusCodes.Status404NotFound, "VERSION_NOT_FOUND", "Version not found.")
                : ApiHelpers.Success(context, preview);
        }
        catch (ArgumentException exception)
        {
            return Invalid(context, exception.Message);
        }
    }

    public static Task<IResult> Submit(
        Guid versionId, NotificationDecisionRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken) =>
        Transition(versionId, "submit", request, context, service, cancellationToken);

    public static Task<IResult> Decide(
        Guid versionId, NotificationDecisionRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken) =>
        Transition(versionId, "approve", request, context, service, cancellationToken);

    public static Task<IResult> Activate(
        Guid versionId, NotificationDecisionRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken) =>
        Transition(versionId, "activate", request, context, service, cancellationToken);

    public static Task<IResult> Archive(
        Guid versionId, NotificationDecisionRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken) =>
        Transition(versionId, "archive", request, context, service, cancellationToken);

    public static async Task<IResult> Channels(
        HttpContext context, NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        return ApiHelpers.Success(context,
            await service.Channels(identity.Value.UserId, identity.Value.SessionId, cancellationToken));
    }

    public static async Task<IResult> History(
        HttpContext context, NotificationManagementService service, CancellationToken cancellationToken,
        int pageNumber = 1, int pageSize = 20)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        try
        {
            return ApiHelpers.Success(context, await service.History(pageNumber, pageSize,
                identity.Value.UserId, identity.Value.SessionId, cancellationToken));
        }
        catch (ArgumentOutOfRangeException)
        {
            return ApiHelpers.Error(context, StatusCodes.Status400BadRequest,
                "INVALID_PAGE", "The history page request is invalid.");
        }
    }

    public static async Task<IResult> SettingsReadiness(
        HttpContext context, NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        return ApiHelpers.Success(context, await service.SettingsReadiness(identity.Value.UserId,
            identity.Value.SessionId, cancellationToken));
    }

    private static async Task<IResult> Transition(
        Guid versionId, string action, NotificationDecisionRequest request, HttpContext context,
        NotificationManagementService service, CancellationToken cancellationToken)
    {
        var identity = ApiHelpers.Identity(context);
        if (identity is null)
            return Unauthorized(context);
        try
        {
            var rows = await service.Transition(versionId, action, request, identity.Value.UserId,
                identity.Value.SessionId, ApiHelpers.Metadata(context), cancellationToken);
            return rows.Count == 0
                ? ApiHelpers.Error(context, StatusCodes.Status404NotFound, "VERSION_NOT_FOUND", "Version not found.")
                : ApiHelpers.Success(context, rows);
        }
        catch (ArgumentException exception)
        {
            return Invalid(context, exception.Message);
        }
        catch (SqlException exception) when (exception.Number == 53201)
        {
            return Conflict(context);
        }
    }

    private static IResult Unauthorized(HttpContext context) =>
        ApiHelpers.Error(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Login required.");

    private static IResult Invalid(HttpContext context, string message) =>
        ApiHelpers.Error(context, StatusCodes.Status400BadRequest, "INVALID_NOTIFICATION_REQUEST", message);

    private static IResult Conflict(HttpContext context) =>
        ApiHelpers.Error(context, StatusCodes.Status409Conflict,
            "NOTIFICATION_VERSION_CONFLICT", "The notification version changed or cannot make this transition.");
}
