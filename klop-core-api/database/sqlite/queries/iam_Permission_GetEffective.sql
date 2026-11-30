SELECT DISTINCT p.PermissionCode
FROM iam_ServiceAccountRoles AS sar
INNER JOIN iam_Roles AS r ON r.RoleId = sar.RoleId AND r.IsActive = 1
INNER JOIN iam_RolePermissions AS rp ON rp.RoleId = r.RoleId
INNER JOIN iam_Permissions AS p ON p.PermissionCode = rp.PermissionCode AND p.IsActive = 1
WHERE sar.ServiceAccountId = @ServiceAccountId
ORDER BY p.PermissionCode;
