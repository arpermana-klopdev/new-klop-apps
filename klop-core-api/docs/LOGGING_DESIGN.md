# Logging and observability

Serilog writes a fixed, structured request-completion event to console. ASP.NET
Core hosting request diagnostics are suppressed because their default message
includes the raw request URL and query string. The application event uses the
matched route template, not the request path or query. OpenTelemetry
instrumentation has no exporter configured; OTLP export is HOLD and makes no
network connection.

Correlation middleware accepts a bounded safe `X-Correlation-ID` or generates
one; the response and trace receive it. Operational persistence stores the
correlation ID only when it parses as a GUID, trace IDs only as 32 hexadecimal
characters, and request IDs only when they match the bounded identifier
allowlist.

In Development only, a 512-entry bounded channel sends safe operational
request records to `ApplicationLogRepository` using the existing Dapper named
query `log_ApplicationLog_Insert.sql`. The queue does not block requests and
drops the newest record when full; database write failures are counted and
isolated without logging recursively. The safe console event is the fallback.
Shutdown completes the channel and drains queued records within the host
shutdown deadline; if that deadline expires, cancellation stops the writer and
remaining records are dropped. Production has no active database log sink.

Only fixed event code/template, UTC timestamp, level, application/environment,
safe route template, allowlisted method/status/duration, validated IDs, and a
verified service-account ID are written. Tenant and exception fields remain
null because this API has no trusted tenant context and exceptions are never
copied into operational logs. User-supplied headers, raw paths/query, auth
headers, API keys, secret references/values, connection strings, bodies,
untrusted free-form properties, and exception text are excluded. Framework
request diagnostics are suppressed on console; application fallback logs use
the same safe fields.

The shared `KlopCore:Logging:DatabaseEnabled` default is false and the
Development configuration explicitly enables persistence. The seeded
`logging.enabled` and `logging.minimum-level` database values remain metadata;
they do not dynamically override host configuration. Log levels and environment
codes use the database reference tables. Audit records remain transactionally
separate, and security events retain their separate policy. No retention or
deletion job is active.
