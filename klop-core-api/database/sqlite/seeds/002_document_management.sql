INSERT OR IGNORE INTO mst_DocumentTypes (DocumentTypeCode, DisplayName, IsActive) VALUES
    ('INVOICE', 'Invoice', 1),
    ('BILL_OF_LADING', 'Bill of Lading', 1),
    ('INSURANCE', 'Insurance', 1),
    ('PACKING_LIST', 'Packing List', 1),
    ('CERTIFICATE_OF_ORIGIN', 'Certificate of Origin', 1),
    ('CUSTOMS_BILLING', 'Customs Billing', 1),
    ('CUSTOMS_PAYMENT', 'Customs Payment', 1),
    ('IMPORT_DECLARATION', 'Import Declaration', 1),
    ('PURCHASE_ORDER', 'Purchase Order', 1),
    ('PAYMENT_SLIP', 'Payment Slip', 1);

INSERT OR IGNORE INTO iam_Permissions (PermissionCode, DisplayName, Description, IsActive) VALUES
    ('document.read', 'Read tenant documents', 'Read documents and groups in the verified tenant.', 1),
    ('document.upload', 'Upload tenant documents', 'Upload private document files for the verified tenant.', 1),
    ('document.group.manage', 'Manage document groups', 'Manage tenant document groups and membership.', 1),
    ('document.review', 'Review document versions', 'Approve or reject an exact tenant document version.', 1),
    ('document.configuration.read', 'Read document configuration', 'Read scoped document setup configuration.', 1),
    ('document.configuration.manage', 'Manage document configuration', 'Draft, validate, and publish scoped document setup configuration.', 1);

INSERT OR IGNORE INTO iam_RolePermissions (RoleId, PermissionCode)
SELECT '68c4fe11-49aa-4ba2-9000-000000000101', PermissionCode
FROM iam_Permissions
WHERE PermissionCode IN ('document.read', 'document.upload', 'document.group.manage');

INSERT OR IGNORE INTO iam_RolePermissions (RoleId, PermissionCode)
SELECT '68c4fe11-49aa-4ba2-9000-000000000102', PermissionCode
FROM iam_Permissions
WHERE PermissionCode IN (
    'document.read',
    'document.upload',
    'document.group.manage',
    'document.review',
    'document.configuration.read',
    'document.configuration.manage'
);

INSERT OR IGNORE INTO cfg_DocumentManagementConfigVersions
    (ConfigVersionId, ScopeCode, ConfigTypeCode, ConfigKey, VersionNumber, StatusCode,
     ConfigurationJson, CreatedByActorReference, CreatedAtUtc,
     PublishedByActorReference, PublishedAtUtc)
VALUES
    ('d02c0000-0000-4000-8000-000000000001', 'PLATFORM', 'UPLOAD_POLICY', 'default',
     1, 'PUBLISHED',
     '{"maxFiles":10,"maxFileBytes":20971520,"maxBatchBytes":67108864,"allowedContentTypes":["application/pdf"]}',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00'),
    ('d02c0000-0000-4000-8000-000000000002', 'PLATFORM', 'REVIEW_POLICY', 'default',
     1, 'PUBLISHED',
     '{"reasonRequiredForRejection":true,"maxReasonLength":1000}',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00'),
    ('d02c0000-0000-4000-8000-000000000003', 'PLATFORM', 'MASTER_DATA', 'document-types',
     1, 'PUBLISHED',
     '{"items":[{"code":"INVOICE","displayName":"Invoice","isActive":true},{"code":"BILL_OF_LADING","displayName":"Bill of Lading","isActive":true},{"code":"INSURANCE","displayName":"Insurance","isActive":true},{"code":"PACKING_LIST","displayName":"Packing List","isActive":true},{"code":"CERTIFICATE_OF_ORIGIN","displayName":"Certificate of Origin","isActive":true},{"code":"CUSTOMS_BILLING","displayName":"Customs Billing","isActive":true},{"code":"CUSTOMS_PAYMENT","displayName":"Customs Payment","isActive":true},{"code":"IMPORT_DECLARATION","displayName":"Import Declaration","isActive":true},{"code":"PURCHASE_ORDER","displayName":"Purchase Order","isActive":true},{"code":"PAYMENT_SLIP","displayName":"Payment Slip","isActive":true}]}',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00',
     'system-seed', '2026-12-01T00:00:00.0000000+00:00');
