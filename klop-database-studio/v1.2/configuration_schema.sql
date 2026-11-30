CREATE TABLE cfg__ConfigurationManagementPolicies (
 ConfigurationKey TEXT PRIMARY KEY NOT NULL, Category TEXT NOT NULL, ValueType TEXT NOT NULL,
 StorageType TEXT NOT NULL, RequiresApproval INTEGER NOT NULL CHECK(RequiresApproval IN (0,1)),
 RequiresRestart INTEGER NOT NULL CHECK(RequiresRestart IN (0,1)), MinimumInteger INTEGER, MaximumInteger INTEGER,
 IsManageable INTEGER NOT NULL DEFAULT 0 CHECK(IsManageable IN (0,1)),
 ManagementStatus TEXT NOT NULL DEFAULT 'HOLD' CHECK(ManagementStatus IN ('HOLD','ACTIVE')),
 CreatedAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')), UpdatedAtUtc TEXT,
 RowVersion BLOB NOT NULL DEFAULT (randomblob(8)) CHECK(length(RowVersion)=8),
 CHECK(IsManageable=0 OR ManagementStatus='ACTIVE'),
 CHECK((MinimumInteger IS NULL AND MaximumInteger IS NULL) OR
       (ValueType='INTEGER' AND MinimumInteger IS NOT NULL AND MaximumInteger IS NOT NULL AND MinimumInteger<=MaximumInteger))
);
CREATE TABLE cfg__ConfigurationChangeRequests (
 RequestId TEXT PRIMARY KEY NOT NULL DEFAULT (lower(hex(randomblob(16)))),
 ConfigurationKey TEXT NOT NULL REFERENCES cfg__ConfigurationManagementPolicies(ConfigurationKey),
 ProposedInteger INTEGER NOT NULL CHECK(typeof(ProposedInteger)='integer' AND ProposedInteger BETWEEN 1 AND 120),
 ExpectedVersionNumber INTEGER NOT NULL CHECK(typeof(ExpectedVersionNumber)='integer' AND ExpectedVersionNumber>0),
 ExpectedTargetRowVersion BLOB NOT NULL CHECK(typeof(ExpectedTargetRowVersion)='blob' AND length(ExpectedTargetRowVersion)=8),
 ExpectedPolicyRowVersion BLOB NOT NULL CHECK(typeof(ExpectedPolicyRowVersion)='blob' AND length(ExpectedPolicyRowVersion)=8),
 ReasonCode TEXT NOT NULL CHECK(ReasonCode IN ('ROUTINE_MAINTENANCE','CAPACITY_ADJUSTMENT','INCIDENT_FOLLOWUP')),
 StatusCode TEXT NOT NULL DEFAULT 'DRAFT' CHECK(StatusCode IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELED','APPLIED')),
 RequesterUserId INTEGER NOT NULL REFERENCES iam__Users(UserId) CHECK(RequesterUserId>0),
 ApproverUserId INTEGER REFERENCES iam__Users(UserId), AppliedByUserId INTEGER REFERENCES iam__Users(UserId),
 CreatedAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
 UpdatedAtUtc TEXT, SubmittedAtUtc TEXT, DecidedAtUtc TEXT, AppliedAtUtc TEXT,
 RowVersion BLOB NOT NULL DEFAULT (randomblob(8)) CHECK(length(RowVersion)=8),
 CHECK(ConfigurationKey='database.command_timeout_seconds'),
 CHECK((ApproverUserId IS NULL OR ApproverUserId<>RequesterUserId)
   AND (AppliedByUserId IS NULL OR AppliedByUserId<>RequesterUserId)
   AND (ApproverUserId IS NULL OR AppliedByUserId IS NULL OR ApproverUserId<>AppliedByUserId)),
 CHECK((StatusCode='DRAFT' AND SubmittedAtUtc IS NULL AND DecidedAtUtc IS NULL AND AppliedAtUtc IS NULL AND ApproverUserId IS NULL AND AppliedByUserId IS NULL)
 OR (StatusCode='SUBMITTED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NULL AND AppliedAtUtc IS NULL AND ApproverUserId IS NULL AND AppliedByUserId IS NULL)
 OR (StatusCode IN ('APPROVED','REJECTED') AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL AND AppliedAtUtc IS NULL AND ApproverUserId IS NOT NULL AND AppliedByUserId IS NULL)
 OR (StatusCode='CANCELED' AND AppliedAtUtc IS NULL AND AppliedByUserId IS NULL AND ((DecidedAtUtc IS NULL AND ApproverUserId IS NULL) OR (SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL AND ApproverUserId IS NOT NULL)))
 OR (StatusCode='APPLIED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL AND AppliedAtUtc IS NOT NULL AND ApproverUserId IS NOT NULL AND AppliedByUserId IS NOT NULL))
) WITHOUT ROWID;
CREATE TABLE cfg__ConfigurationChangeDecisions (
 DecisionId INTEGER PRIMARY KEY AUTOINCREMENT, RequestId TEXT NOT NULL UNIQUE REFERENCES cfg__ConfigurationChangeRequests(RequestId),
 DecisionCode TEXT NOT NULL CHECK(DecisionCode IN ('APPROVE','REJECT')),
 ActorUserId INTEGER NOT NULL REFERENCES iam__Users(UserId),
 OccurredAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
);
CREATE TABLE cfg__ConfigurationAppliedHistory (
 HistoryId INTEGER PRIMARY KEY AUTOINCREMENT, RequestId TEXT NOT NULL UNIQUE REFERENCES cfg__ConfigurationChangeRequests(RequestId),
 ConfigurationKey TEXT NOT NULL, VersionNumber INTEGER NOT NULL CHECK(VersionNumber>0),
 AppliedInteger INTEGER NOT NULL, ReasonCode TEXT NOT NULL, ActorUserId INTEGER NOT NULL REFERENCES iam__Users(UserId),
 OccurredAtUtc TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
);
CREATE INDEX IX_ConfigurationChangeRequests_StatusCreated ON cfg__ConfigurationChangeRequests(StatusCode,CreatedAtUtc DESC,RequestId DESC);
CREATE INDEX IX_ConfigurationAppliedHistory_Occurred ON cfg__ConfigurationAppliedHistory(OccurredAtUtc DESC,HistoryId DESC);
CREATE TRIGGER trg_ConfigurationChangeRequests_NoReplace BEFORE INSERT ON cfg__ConfigurationChangeRequests
WHEN EXISTS(SELECT 1 FROM cfg__ConfigurationChangeRequests WHERE RequestId=NEW.RequestId)
BEGIN SELECT RAISE(ABORT,'Requests cannot be replaced'); END;
CREATE TRIGGER trg_ConfigurationChangeDecisions_NoReplace BEFORE INSERT ON cfg__ConfigurationChangeDecisions
WHEN EXISTS(SELECT 1 FROM cfg__ConfigurationChangeDecisions WHERE DecisionId=NEW.DecisionId OR RequestId=NEW.RequestId)
BEGIN SELECT RAISE(ABORT,'Decisions cannot be replaced'); END;
CREATE TRIGGER trg_ConfigurationAppliedHistory_NoReplace BEFORE INSERT ON cfg__ConfigurationAppliedHistory
WHEN EXISTS(SELECT 1 FROM cfg__ConfigurationAppliedHistory WHERE HistoryId=NEW.HistoryId OR RequestId=NEW.RequestId)
BEGIN SELECT RAISE(ABORT,'History cannot be replaced'); END;
CREATE TRIGGER trg_ConfigurationChangeRequests_NoDelete BEFORE DELETE ON cfg__ConfigurationChangeRequests BEGIN SELECT RAISE(ABORT,'Requests cannot be deleted'); END;
CREATE TRIGGER trg_ConfigurationChangeRequests_Immutable BEFORE UPDATE ON cfg__ConfigurationChangeRequests
WHEN NEW.RequestId IS NOT OLD.RequestId OR NEW.ConfigurationKey IS NOT OLD.ConfigurationKey
 OR NEW.ExpectedVersionNumber IS NOT OLD.ExpectedVersionNumber OR NEW.ExpectedTargetRowVersion IS NOT OLD.ExpectedTargetRowVersion
 OR NEW.ExpectedPolicyRowVersion IS NOT OLD.ExpectedPolicyRowVersion OR NEW.RequesterUserId IS NOT OLD.RequesterUserId OR NEW.CreatedAtUtc IS NOT OLD.CreatedAtUtc
 OR (NEW.ApproverUserId IS NOT OLD.ApproverUserId AND NOT(OLD.StatusCode='SUBMITTED' AND NEW.StatusCode IN ('APPROVED','REJECTED')))
 OR (NEW.AppliedByUserId IS NOT OLD.AppliedByUserId AND NOT(OLD.StatusCode='APPROVED' AND NEW.StatusCode='APPLIED'))
 OR (NEW.SubmittedAtUtc IS NOT OLD.SubmittedAtUtc AND NOT(OLD.StatusCode='DRAFT' AND NEW.StatusCode='SUBMITTED'))
 OR (NEW.DecidedAtUtc IS NOT OLD.DecidedAtUtc AND NOT(OLD.StatusCode='SUBMITTED' AND NEW.StatusCode IN ('APPROVED','REJECTED')))
 OR (NEW.AppliedAtUtc IS NOT OLD.AppliedAtUtc AND NOT(OLD.StatusCode='APPROVED' AND NEW.StatusCode='APPLIED'))
 OR (NEW.UpdatedAtUtc IS NOT OLD.UpdatedAtUtc AND NOT ((OLD.StatusCode='DRAFT' AND NEW.StatusCode IN ('DRAFT','SUBMITTED','CANCELED')) OR (OLD.StatusCode='SUBMITTED' AND NEW.StatusCode IN ('APPROVED','REJECTED','CANCELED')) OR (OLD.StatusCode='APPROVED' AND NEW.StatusCode IN ('APPLIED','CANCELED'))))
 OR ((OLD.StatusCode<>'DRAFT' OR NEW.StatusCode<>'DRAFT') AND (NEW.ProposedInteger IS NOT OLD.ProposedInteger OR NEW.ReasonCode IS NOT OLD.ReasonCode))
 OR NOT ((OLD.StatusCode='DRAFT' AND NEW.StatusCode IN ('DRAFT','SUBMITTED','CANCELED')) OR (OLD.StatusCode='SUBMITTED' AND NEW.StatusCode IN ('SUBMITTED','APPROVED','REJECTED','CANCELED')) OR (OLD.StatusCode='APPROVED' AND NEW.StatusCode IN ('APPROVED','APPLIED','CANCELED')) OR (OLD.StatusCode=NEW.StatusCode AND OLD.StatusCode IN ('REJECTED','CANCELED','APPLIED')))
BEGIN SELECT RAISE(ABORT,'Immutable request or invalid transition'); END;
CREATE TRIGGER trg_ConfigurationChangeDecisions_NoUpdate BEFORE UPDATE ON cfg__ConfigurationChangeDecisions BEGIN SELECT RAISE(ABORT,'Decisions append-only'); END;
CREATE TRIGGER trg_ConfigurationChangeDecisions_NoDelete BEFORE DELETE ON cfg__ConfigurationChangeDecisions BEGIN SELECT RAISE(ABORT,'Decisions append-only'); END;
CREATE TRIGGER trg_ConfigurationAppliedHistory_NoUpdate BEFORE UPDATE ON cfg__ConfigurationAppliedHistory BEGIN SELECT RAISE(ABORT,'History append-only'); END;
CREATE TRIGGER trg_ConfigurationAppliedHistory_NoDelete BEFORE DELETE ON cfg__ConfigurationAppliedHistory BEGIN SELECT RAISE(ABORT,'History append-only'); END;
