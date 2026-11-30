using Microsoft.AspNetCore.Authorization;

namespace KLOP.Core.Api.Authorization;

public sealed record PermissionRequirement(string PermissionCode) : IAuthorizationRequirement;
