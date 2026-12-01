# Database ERD

The committed Database Studio diagram describes the frozen v1 snapshot:
[database/studio/DATABASE_ERD.md](../database/studio/DATABASE_ERD.md). The
additive runtime v2 document-management ERD is maintained in
[DOCUMENT_MANAGEMENT_V1_1.md](DOCUMENT_MANAGEMENT_V1_1.md).

V1 foreign-key groups cover identity/type, identity/API key,
roles/permissions, configuration catalogs, audit actor/tenant reference, and
log actor/tenant reference. V2 additionally constrains document/version/group,
upload-batch, and review relationships by tenant. Processing job/OCR/AI/invoice
entities in the historical proposal are not implemented tables.
