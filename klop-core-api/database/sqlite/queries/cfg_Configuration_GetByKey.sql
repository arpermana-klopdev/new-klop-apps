SELECT
    c.ConfigurationKey AS Key,
    c.CategoryCode AS Category,
    c.ValueTypeCode AS ValueType,
    c.IsSensitive AS Sensitive,
    c.IsEditable AS Editable,
    c.RequiresRestart,
    c.Version
FROM cfg_SystemConfigurations AS c
WHERE c.IsActive = 1
ORDER BY c.ConfigurationKey;
