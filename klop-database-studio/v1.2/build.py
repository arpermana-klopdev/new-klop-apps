"""Build an offline v1.2 projection from the exact verified v1.1 snapshot."""
import argparse
import hashlib
import json
import pathlib
import sqlite3
import shutil

ROOT = pathlib.Path(__file__).resolve().parent
SOURCE = '653d8ce8c89d212e74d52af5b359a16c46632bef'
BASE_MANIFEST = 'e2a2299fa70c09e9dba8497bcdce9a4e77becf2e'
BASE_DB = '2e52eaba8fab9e2b151d97633ab42199329545dce0f97864c4ca029b1ede4842'
NOW = '2026-11-30T00:00:00.000Z'
PERMISSIONS = [
 ('read','Read configuration catalog','Read only explicitly classified safe configuration metadata.'),
 ('request.create','Create configuration request','Create a draft for an explicitly eligible policy key.'),
 ('request.edit','Edit configuration request','Edit an owned draft before submission.'),
 ('request.submit','Submit configuration request','Submit a draft for independent approval.'),
 ('request.cancel','Cancel configuration request','Cancel an owned draft or submitted request.'),
 ('approve','Approve configuration request','Approve or reject a submitted request; self-approval is denied.'),
 ('apply','Apply approved configuration','Apply a separately approved configuration request exactly once.'),
 ('history','Read configuration history','Read paginated safe applied-change history.'),
]
POLICIES = [
 ('auth.access_token_minutes','Authentication','INTEGER',5,60),
 ('auth.refresh_token_days','Authentication','INTEGER',1,30),
 ('auth.email_verification_hours','Authentication','INTEGER',1,24),
 ('security.max_login_attempts','Security','INTEGER',3,10),
 ('security.password.min_length','Security','INTEGER',12,128),
 ('security.auth_requests_per_minute','Security','INTEGER',1,120),
 ('registration.personal.enabled','Registration','BOOLEAN',None,None),
 ('registration.organization.enabled','Registration','BOOLEAN',None,None),
 ('registration.legal_consent_enforcement','Registration','BOOLEAN',None,None),
 ('notification.email_verification_templates.enabled','Notifications','BOOLEAN',None,None),
 ('notification.email_verification_delivery_audit.enabled','Notifications','BOOLEAN',None,None),
 ('database.command_timeout_seconds','Database','INTEGER',1,120),
]

def git_blob(data):
    return hashlib.sha1(b'blob '+str(len(data)).encode()+b'\0'+data).hexdigest()

def verify_base(base):
    manifest = (base/'SHA256SUMS.txt').read_bytes()
    if git_blob(manifest) != BASE_MANIFEST:
        raise ValueError('Unexpected v1.1 manifest')
    for line in manifest.decode().splitlines():
        digest, name = line.split('  ', 1)
        if pathlib.Path(name).name != name or hashlib.sha256((base/name).read_bytes()).hexdigest() != digest:
            raise ValueError('v1.1 checksum mismatch: '+name)
    if hashlib.sha256((base/'KlopPlatform.db').read_bytes()).hexdigest() != BASE_DB:
        raise ValueError('Unexpected v1.1 database')
    with sqlite3.connect((base/'KlopPlatform.db').resolve().as_uri()+'?mode=ro', uri=True) as c:
        if c.execute("SELECT Value FROM studio__Metadata WHERE Key='studio_version'").fetchone() != ('1.1',):
            raise ValueError('Unexpected input version')

def statements(text):
    buf = ''
    for line in text.splitlines(keepends=True):
        buf += line
        if sqlite3.complete_statement(buf):
            yield buf
            buf = ''
    if buf.strip():
        raise ValueError('Incomplete SQL')

def build(base, output):
    base = pathlib.Path(base)
    output = pathlib.Path(output)
    paths = [output, output.parent/'schema_definition.json', output.parent/'seed_projection.json']
    if len({p.resolve() for p in paths}) != 3:
        raise FileExistsError('Refusing to overwrite output artifacts')
    verify_base(base)
    owned = []
    try:
        for path in paths:
            handle = path.open('xb')
            stat = path.stat()
            owned.append((path, handle, stat.st_dev, stat.st_ino))
        with (base/'KlopPlatform.db').open('rb') as source:
            shutil.copyfileobj(source, owned[0][1])
        owned[0][1].close()
        with sqlite3.connect(output) as c:
            c.execute('PRAGMA foreign_keys=ON')
            c.execute('BEGIN IMMEDIATE')
            for statement in statements((ROOT/'configuration_schema.sql').read_text()):
                c.execute(statement)
            c.executemany('INSERT INTO cfg__ConfigurationManagementPolicies(ConfigurationKey,Category,ValueType,StorageType,RequiresApproval,RequiresRestart,MinimumInteger,MaximumInteger,IsManageable,ManagementStatus,CreatedAtUtc) VALUES(?,?,?,\'PLAIN\',1,1,?,?,0,\'HOLD\',?)', [(*p,NOW) for p in POLICIES])
            scope = c.execute("SELECT RoleScopeId FROM mst__RoleScopes WHERE Code='PLATFORM'").fetchone()[0]
            for order, (action, name, desc) in enumerate(PERMISSIONS, 830):
                code = 'platform.configurations.'+action
                cur = c.execute('INSERT INTO mst__Permissions(RoleScopeId,Code,Name,Description,SortOrder,CreatedAtUtc) VALUES(?,?,?,?,?,?)', (scope,code,name,desc,order,NOW))
                c.execute("INSERT INTO mst__PermissionMatrixMetadata(PermissionId,ModuleCode,ResourceCode,ActionCode,PermissionDescription,ReadinessCode,RestrictionReason,UpdatedAtUtc) VALUES(?,'platform','configurations',?,?,'HOLD',?,?)", (cur.lastrowid,action,desc,'Unassigned and held for separate owner review; no effective grant is implied.',NOW))
            for key, value in {'studio_version':'1.2','source_commit':SOURCE,'status':'OFFLINE PROPOSAL / NOT LIVE / NOT FROZEN','rbac':'No grants; notification and configuration permissions HOLD','config':'22 inherited placeholders; 12 locked policy rows; no target or value added','migration':'No SQL Server execution; v1.10-v1.12 remain HOLD'}.items():
                c.execute('UPDATE studio__Metadata SET Value=? WHERE Key=?', (value,key))
            for name in ('ConfigurationManagementPolicies','ConfigurationChangeRequests','ConfigurationChangeDecisions','ConfigurationAppliedHistory'):
                c.execute('INSERT INTO studio__SourceObjects VALUES(?,?,?,?)',('cfg.'+name,'cfg__'+name,'v1.12','OFFLINE PROJECTION / SQL HOLD'))
            c.execute('INSERT INTO studio__ChangeLog(Version,Summary,ChangedAtUtc) VALUES(?,?,?)',('1.2','Project locked configuration policy and change lifecycle; no grants, targets or actors',NOW))
            if c.execute('PRAGMA integrity_check').fetchall() != [('ok',)] or c.execute('PRAGMA foreign_key_check').fetchall():
                raise ValueError('Invalid projection')
        with sqlite3.connect(output) as c:
            objects = [{'type':t,'name':n,'table':tbl,'sqlite_sql':s} for t,n,tbl,s in c.execute("SELECT type,name,tbl_name,sql FROM sqlite_master WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' ORDER BY type,name")]
        seed = json.loads((base/'seed_projection.json').read_text())
        seed['v1.2'] = {'source_commit':SOURCE,'policies':[list(p) for p in POLICIES], 'new_permissions_unassigned':['platform.configurations.'+p[0] for p in PERMISSIONS], 'actual_role_mappings':0, 'target_rows_added':0}
        owned[1][1].write((json.dumps({'source_commit':SOURCE,'studio_version':'1.2','status':'SQL HOLD / OFFLINE ONLY','objects':objects},indent=2)+'\n').encode())
        owned[2][1].write((json.dumps(seed,indent=2)+'\n').encode())
    except Exception:
        for path, handle, device, inode in owned:
            handle.close()
            try:
                stat = path.stat()
                if (stat.st_dev, stat.st_ino) == (device, inode):
                    path.unlink()
            except FileNotFoundError:
                pass
        raise
    finally:
        for _, handle, _, _ in owned:
            handle.close()

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base', type=pathlib.Path, default=ROOT.parent/'v1.1')
    parser.add_argument('--output', type=pathlib.Path, default=ROOT/'KlopPlatform.db')
    args = parser.parse_args()
    build(args.base, args.output)
