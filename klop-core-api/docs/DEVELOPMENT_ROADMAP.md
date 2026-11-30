# Development roadmap

1. Complete independent security review and approve the initial permission
   matrix and network/HTTPS boundary.
2. Review and approve SQL Server schema, stored procedure contracts, connection
   secret delivery, and concurrency rules; only then validate against an
   isolated SQL Server test environment.
3. Decide and implement database-backed application-log ingestion and
   retention policy without recursive sink failures.
4. Review production configuration/bootstrap, migrations, deployment, backup,
   rotation, and readiness policy.
5. Add approved master-data, tenant-reference, and monitoring contracts.
6. Design versioned HTTP integration contracts between Platform API and CORE.
7. Implement business capabilities only after separate authorization and
   domain design: connectors, documents, jobs, workflows, OCR/AI, mapping,
   validation, output generation, and external integrations.

RabbitMQ/Kafka, OCR/AI SDKs, CEISA connectivity, scheduling, automatic
Production migrations, and real credential activation are deliberately not
included in this foundation.
