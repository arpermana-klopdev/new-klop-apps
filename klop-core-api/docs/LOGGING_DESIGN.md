# Logging and observability

Serilog structured request/application logging writes to console, which remains
available when the database is unavailable. OpenTelemetry instruments ASP.NET
Core, outbound HTTP, and SQL Client tracing and configures the OTLP exporter.
Correlation middleware accepts only a safe, bounded `X-Correlation-ID` or
generates one; the response and trace receive the identifier.

Authentication outcomes and authorization denials are persisted as separate
security events. Events carry only a public key identifier (never the
presented key); remote IP addresses are not collected.

`log_ApplicationLogs` and its parameterized insert query define the sanitized
database record contract. Database log ingestion and log-level/retention
configuration activation are not yet wired to a Serilog database sink. No
retention or deletion job is active. The schema includes UTC time, level,
application/environment, source/event, template, sanitized properties,
correlation/trace/request IDs, actor/tenant, route/status/duration, and
sanitized exception type.

Do not log API keys, auth headers, secrets, connection strings, request/response
bodies, documents, or sensitive personal data. No database-log failure is
reported through the same logger, preventing recursion; console remains the
fallback. Operational deployment must configure a collector endpoint as
approved.
