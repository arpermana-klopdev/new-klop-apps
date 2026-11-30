"""Validate the v1.2 snapshot read-only using disposable in-memory fixtures."""
import argparse
import hashlib
import json
import pathlib
import sqlite3
import build

ROOT = pathlib.Path(__file__).resolve().parent

def validate(db, base):
    db = pathlib.Path(db).resolve()
    before = hashlib.sha256(db.read_bytes()).hexdigest()
    build.verify_base(pathlib.Path(base))
    # Reuse the pinned v1.1 tests with only the two expected inventory changes.
    text = (pathlib.Path(base)/'validate.py').read_text()
    for old, new in [('len(counts)==63','len(counts)==67'), ("counts['mst__PermissionMatrixMetadata']==37","counts['mst__PermissionMatrixMetadata']==45")]:
        if text.count(old) != 1:
            raise ValueError('Unexpected prior validator')
        text = text.replace(old, new)
    scope = {'__name__':'prior_validator', '__file__':str(ROOT/'validate.py')}
    exec(compile(text, 'pinned_v1.1_validator', 'exec'), scope)
    prior = scope['validate'](db)
    source = sqlite3.connect(db.as_uri()+'?mode=ro', uri=True)
    c = sqlite3.connect(':memory:')
    source.backup(c)
    source.close()
    c.execute('PRAGMA foreign_keys=ON')
    checks = {}
    def check(name, ok):
        if not ok:
            raise AssertionError(name)
        checks[name] = 'PASS'
    def reject(name, sql, args=()):
        try:
            c.execute(sql,args)
        except sqlite3.IntegrityError:
            checks[name] = 'PASS (rejected)'
        else:
            raise AssertionError(name+' accepted')
    def one(sql, args=()):
        return c.execute(sql,args).fetchone()[0]
    try:
        counts = {n:one('SELECT count(*) FROM "'+n+'"') for n, in c.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'")}
        check('inventory', len(counts)==67 and sum(n.startswith('studio__') for n in counts)==3)
        actual = c.execute('SELECT ConfigurationKey,Category,ValueType,MinimumInteger,MaximumInteger FROM cfg__ConfigurationManagementPolicies ORDER BY ConfigurationKey').fetchall()
        check('exact_policy_rows',actual==sorted(build.POLICIES))
        check('all_policies_locked',one("SELECT count(*) FROM cfg__ConfigurationManagementPolicies WHERE StorageType='PLAIN' AND RequiresApproval=1 AND RequiresRestart=1 AND IsManageable=0 AND ManagementStatus='HOLD'")==12)
        rows = c.execute("SELECT p.Code,p.Name,p.Description,p.SortOrder,m.ModuleCode,m.ResourceCode,m.ActionCode,m.PermissionDescription,m.ReadinessCode,m.RestrictionReason,r.AllowsEffective,r.AllowsMatrixEdit,s.Code,p.IsActive,p.IsSystem,r.IsActive FROM mst__Permissions p JOIN mst__PermissionMatrixMetadata m USING(PermissionId) JOIN mst__PermissionReadinessStatuses r ON r.Code=m.ReadinessCode JOIN mst__RoleScopes s ON s.RoleScopeId=p.RoleScopeId WHERE p.Code LIKE 'platform.configurations.%' ORDER BY p.SortOrder").fetchall()
        expected = [('platform.configurations.'+a,n,d,i,'platform','configurations',a,d,'HOLD','Unassigned and held for separate owner review; no effective grant is implied.',0,0,'PLATFORM',1,1,1) for i,(a,n,d) in enumerate(build.PERMISSIONS,830)]
        check('exact_permission_metadata', rows==expected)
        check('new_tables_empty',all(counts['cfg__'+x]==0 for x in ('ConfigurationChangeRequests','ConfigurationChangeDecisions','ConfigurationAppliedHistory')))
        check('no_policy_target_fk',not c.execute('PRAGMA foreign_key_list(cfg__ConfigurationManagementPolicies)').fetchall())
        with sqlite3.connect((pathlib.Path(base)/'KlopPlatform.db').resolve().as_uri()+'?mode=ro', uri=True) as original:
            check('configuration_rows_unchanged',c.execute('SELECT * FROM cfg__SystemConfigurations ORDER BY ConfigurationKey').fetchall()==original.execute('SELECT * FROM cfg__SystemConfigurations ORDER BY ConfigurationKey').fetchall())
            check('prior_permissions_unchanged',c.execute("SELECT * FROM mst__Permissions WHERE Code NOT LIKE 'platform.configurations.%' ORDER BY PermissionId").fetchall()==original.execute('SELECT * FROM mst__Permissions ORDER BY PermissionId').fetchall())
            check('prior_metadata_unchanged',c.execute("SELECT m.* FROM mst__PermissionMatrixMetadata m JOIN mst__Permissions p USING(PermissionId) WHERE p.Code NOT LIKE 'platform.configurations.%' ORDER BY m.PermissionId").fetchall()==original.execute('SELECT * FROM mst__PermissionMatrixMetadata ORDER BY PermissionId').fetchall())
            objects = original.execute("SELECT type,name,tbl_name,sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name").fetchall()
            check('prior_schema_unchanged',all(c.execute("SELECT type,name,tbl_name,sql FROM sqlite_master WHERE type=? AND name=?",row[:2]).fetchone()==row for row in objects))
            excluded = {'studio__Metadata','studio__SourceObjects','studio__ChangeLog','mst__Permissions','mst__PermissionMatrixMetadata'}
            tables = [n for n, in original.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'") if n not in excluded]
            check('prior_other_table_contents_unchanged',all(sorted(c.execute('SELECT * FROM "'+n+'"').fetchall(),key=repr)==sorted(original.execute('SELECT * FROM "'+n+'"').fetchall(),key=repr) for n in tables))
        c.execute('BEGIN')
        reject('policy_invalid_status',"UPDATE cfg__ConfigurationManagementPolicies SET ManagementStatus='OTHER' WHERE ConfigurationKey='database.command_timeout_seconds'")
        reject('policy_manageable_hold',"UPDATE cfg__ConfigurationManagementPolicies SET IsManageable=1 WHERE ConfigurationKey='database.command_timeout_seconds'")
        reject('policy_reversed_bounds',"UPDATE cfg__ConfigurationManagementPolicies SET MinimumInteger=121 WHERE ConfigurationKey='database.command_timeout_seconds'")
        reject('policy_non_integer_bounds',"UPDATE cfg__ConfigurationManagementPolicies SET ValueType='BOOLEAN' WHERE ConfigurationKey='database.command_timeout_seconds'")
        ids = [c.execute('INSERT INTO iam__Users(Email,NormalizedEmail,DisplayName) VALUES(?,?,?)', (f'fixture{i}@example.invalid',f'FIXTURE{i}@EXAMPLE.INVALID','Fixture')).lastrowid for i in range(3)]
        insert = 'INSERT INTO cfg__ConfigurationChangeRequests(RequestId,ConfigurationKey,ProposedInteger,ExpectedVersionNumber,ExpectedTargetRowVersion,ExpectedPolicyRowVersion,ReasonCode,RequesterUserId) VALUES(?,?,?,?,?,?,?,?)'
        args = ('r1','database.command_timeout_seconds',30,1,b'12345678',b'12345678','ROUTINE_MAINTENANCE',ids[0])
        def altered(index, value):
            x = list(args); x[index] = value
            return x
        reject('invalid_key',insert,altered(1,'auth.access_token_minutes'))
        reject('missing_policy',insert,altered(1,'absent'))
        reject('invalid_type',insert,altered(2,'abc'))
        reject('lower_bound',insert,altered(2,0))
        reject('upper_bound',insert,altered(2,121))
        reject('invalid_version',insert,altered(3,0))
        reject('invalid_rowversion',insert,altered(4,b'x'))
        reject('invalid_reason',insert,altered(6,'OTHER'))
        reject('requester_fk',insert,altered(7,99999))
        c.execute(insert,args)
        vulnerable = sqlite3.connect(':memory:')
        try:
            vulnerable.execute('PRAGMA foreign_keys=ON')
            vulnerable.execute('CREATE TABLE iam__Users(UserId INTEGER PRIMARY KEY)')
            vulnerable.execute('INSERT INTO iam__Users VALUES(?)',(ids[0],))
            vulnerable.execute('CREATE TABLE cfg__ConfigurationManagementPolicies(ConfigurationKey TEXT PRIMARY KEY)')
            vulnerable.execute("INSERT INTO cfg__ConfigurationManagementPolicies VALUES('database.command_timeout_seconds')")
            ddl = one("SELECT sql FROM sqlite_master WHERE name='cfg__ConfigurationChangeRequests'")
            vulnerable.execute(ddl.replace(' WITHOUT ROWID',''))
            for name in ('trg_ConfigurationChangeRequests_NoReplace','trg_ConfigurationChangeRequests_NoDelete'):
                vulnerable.execute(one('SELECT sql FROM sqlite_master WHERE name=?',(name,)))
            vulnerable.execute(insert,args)
            rowid = vulnerable.execute("SELECT rowid FROM cfg__ConfigurationChangeRequests WHERE RequestId='r1'").fetchone()[0]
            vulnerable.execute("INSERT OR REPLACE INTO cfg__ConfigurationChangeRequests(rowid,RequestId,ConfigurationKey,ProposedInteger,ExpectedVersionNumber,ExpectedTargetRowVersion,ExpectedPolicyRowVersion,ReasonCode,RequesterUserId) VALUES(?,?,?,?,?,?,?,?,?)",(rowid,*altered(0,'r2')))
            check('rowid_bypass_reproduced_on_legacy_shape',vulnerable.execute('SELECT RequestId FROM cfg__ConfigurationChangeRequests').fetchall()==[('r2',)])
        finally:
            vulnerable.close()
        try:
            c.execute("INSERT OR REPLACE INTO cfg__ConfigurationChangeRequests(rowid,RequestId,ConfigurationKey,ProposedInteger,ExpectedVersionNumber,ExpectedTargetRowVersion,ExpectedPolicyRowVersion,ReasonCode,RequesterUserId) VALUES(1,?,?,?,?,?,?,?,?)",altered(0,'r2'))
        except sqlite3.OperationalError as exc:
            check('request_rowid_replace_rejected','no column named rowid' in str(exc) and one("SELECT count(*) FROM cfg__ConfigurationChangeRequests WHERE RequestId='r1'")==1)
        else:
            raise AssertionError('request_rowid_replace_rejected accepted')
        c.execute(insert,altered(0,'r2'))
        check('recursive_triggers_off',one('PRAGMA recursive_triggers')==0)
        reject('request_replace',insert.replace('INSERT INTO','INSERT OR REPLACE INTO'),args)
        reject('invalid_status',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='OTHER' WHERE RequestId='r1'")
        reject('invalid_transition',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPLIED' WHERE RequestId='r1'")
        reject('delete_request',"DELETE FROM cfg__ConfigurationChangeRequests WHERE RequestId='r1'")
        c.execute("UPDATE cfg__ConfigurationChangeRequests SET StatusCode='SUBMITTED',SubmittedAtUtc='s' WHERE RequestId='r1'")
        reject('submitted_content_immutable',"UPDATE cfg__ConfigurationChangeRequests SET ProposedInteger=31 WHERE RequestId='r1'")
        reject('submitted_timestamp_null',"UPDATE cfg__ConfigurationChangeRequests SET SubmittedAtUtc=NULL WHERE RequestId='r1'")
        reject('self_approval',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPROVED',DecidedAtUtc='d',ApproverUserId=? WHERE RequestId='r1'",(ids[0],))
        reject('approver_fk',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPROVED',DecidedAtUtc='d',ApproverUserId=99999 WHERE RequestId='r1'")
        c.execute("UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPROVED',DecidedAtUtc='d',ApproverUserId=? WHERE RequestId='r1'",(ids[1],))
        decision = "INSERT INTO cfg__ConfigurationChangeDecisions(RequestId,DecisionCode,ActorUserId) VALUES('r1',?,?)"
        reject('decision_code',decision,('OTHER',ids[1]))
        reject('decision_actor_fk',decision,('APPROVE',99999))
        c.execute(decision,('APPROVE',ids[1]))
        reject('decision_replace_request',decision.replace('INSERT INTO','INSERT OR REPLACE INTO'),('APPROVE',ids[1]))
        reject('decision_replace_id',"INSERT OR REPLACE INTO cfg__ConfigurationChangeDecisions(DecisionId,RequestId,DecisionCode,ActorUserId) VALUES(1,'r2','APPROVE',?)",(ids[1],))
        reject('decision_unique',decision,('APPROVE',ids[1]))
        reject('decision_update',"UPDATE cfg__ConfigurationChangeDecisions SET DecisionCode='REJECT'")
        reject('decision_delete',"DELETE FROM cfg__ConfigurationChangeDecisions")
        reject('apply_requester',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPLIED',AppliedAtUtc='a',AppliedByUserId=? WHERE RequestId='r1'",(ids[0],))
        reject('apply_approver',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPLIED',AppliedAtUtc='a',AppliedByUserId=? WHERE RequestId='r1'",(ids[1],))
        reject('applier_fk',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPLIED',AppliedAtUtc='a',AppliedByUserId=99999 WHERE RequestId='r1'")
        c.execute('SAVEPOINT applied')
        c.execute("UPDATE cfg__ConfigurationChangeRequests SET StatusCode='APPLIED',AppliedAtUtc='a',AppliedByUserId=? WHERE RequestId='r1'",(ids[2],))
        hist = "INSERT INTO cfg__ConfigurationAppliedHistory(RequestId,ConfigurationKey,VersionNumber,AppliedInteger,ReasonCode,ActorUserId) VALUES('r1','database.command_timeout_seconds',?,30,'ROUTINE_MAINTENANCE',?)"
        reject('history_version',hist,(0,ids[2]))
        reject('history_actor_fk',hist,(1,99999))
        c.execute(hist,(1,ids[2]))
        reject('history_replace_request',hist.replace('INSERT INTO','INSERT OR REPLACE INTO'),(1,ids[2]))
        reject('history_replace_id',"INSERT OR REPLACE INTO cfg__ConfigurationAppliedHistory(HistoryId,RequestId,ConfigurationKey,VersionNumber,AppliedInteger,ReasonCode,ActorUserId) VALUES(1,'r2','database.command_timeout_seconds',1,30,'ROUTINE_MAINTENANCE',?)",(ids[2],))
        reject('history_unique',hist,(1,ids[2]))
        reject('history_update',"UPDATE cfg__ConfigurationAppliedHistory SET AppliedInteger=31")
        reject('history_delete',"DELETE FROM cfg__ConfigurationAppliedHistory")
        reject('terminal_timestamp_immutable',"UPDATE cfg__ConfigurationChangeRequests SET DecidedAtUtc='other' WHERE RequestId='r1'")
        reject('terminal_transition',"UPDATE cfg__ConfigurationChangeRequests SET StatusCode='CANCELED',AppliedAtUtc=NULL,AppliedByUserId=NULL WHERE RequestId='r1'")
        c.execute('ROLLBACK TO applied'); c.execute('RELEASE applied')
        c.execute("UPDATE cfg__ConfigurationManagementPolicies SET RowVersion=x'6162636465666768' WHERE ConfigurationKey='database.command_timeout_seconds'")
        check('stale_policy_fixture',one("SELECT p.RowVersion<>r.ExpectedPolicyRowVersion FROM cfg__ConfigurationManagementPolicies p JOIN cfg__ConfigurationChangeRequests r USING(ConfigurationKey) WHERE r.RequestId='r1'")==1)
        c.execute("UPDATE cfg__ConfigurationChangeRequests SET StatusCode='CANCELED' WHERE RequestId='r1'")
        check('stale_cancel_preserves_evidence',c.execute("SELECT ApproverUserId,DecidedAtUtc FROM cfg__ConfigurationChangeRequests WHERE RequestId='r1'").fetchone()==(ids[1],'d') and one("SELECT count(*) FROM cfg__ConfigurationChangeDecisions WHERE RequestId='r1'")==1)
        reject('cancel_evidence_immutable',"UPDATE cfg__ConfigurationChangeRequests SET ApproverUserId=NULL,DecidedAtUtc=NULL WHERE RequestId='r1'")
        check('fixture_integrity',c.execute('PRAGMA integrity_check').fetchall()==[('ok',)] and not c.execute('PRAGMA foreign_key_check').fetchall())
        c.rollback()
        check('rollback',one('SELECT count(*) FROM iam__Users')==0 and one('SELECT count(*) FROM cfg__ConfigurationChangeRequests')==0)
        check('database_unchanged',hashlib.sha256(db.read_bytes()).hexdigest()==before)
        return {'status':'PASS (offline SQLite only); SQL Server model UNVERIFIED','source_commit':build.SOURCE,'sha256':before,'prior_equivalent_checks':len(prior['checks']),'focused_checks':len(checks),'checks_passed':len(prior['checks'])+len(checks),'prior_checks':prior['checks'],'checks':checks,'row_counts':counts,'sqlite_version':sqlite3.sqlite_version}
    finally:
        c.close()

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--db',type=pathlib.Path,default=ROOT/'KlopPlatform.db')
    parser.add_argument('--base',type=pathlib.Path,default=ROOT.parent/'v1.1')
    parser.add_argument('--report',type=pathlib.Path)
    args = parser.parse_args()
    if args.report:
        report = args.report.resolve()
        protected = {args.db.resolve(), *(p.resolve() for p in ROOT.iterdir() if p.is_file() and p.name != 'validation.json')}
        if not report.is_relative_to(ROOT) or report in protected or report.suffix in ('.db','.sqlite','.sqlite3'):
            parser.error('Report must be a non-database path inside v1.2, not a protected input')
    result = validate(args.db,args.base)
    data = json.dumps(result,indent=2)+'\n'
    print(data)
    if args.report:
        args.report.write_text(data)
