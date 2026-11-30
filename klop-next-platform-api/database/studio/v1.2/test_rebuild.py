"""Independent rebuild, refusal and logical equality checks; scratch stays in v1.2."""
import hashlib
import json
import pathlib
import shutil
import sqlite3
import subprocess
import sys
import build
import validate

ROOT = pathlib.Path(__file__).resolve().parent
WORK = ROOT/'rebuild-test-work'
BASE = ROOT.parent/'v1.1'

def logical(db):
    with sqlite3.connect(pathlib.Path(db).resolve().as_uri()+'?mode=ro', uri=True) as c:
        objects = c.execute("SELECT type,name,tbl_name,sql FROM sqlite_master ORDER BY type,name").fetchall()
        tables = [name for name, in c.execute("SELECT name FROM sqlite_master WHERE type='table' ORDER BY name")]
        data = {}
        for table in tables:
            cols = [row[1] for row in c.execute('PRAGMA table_info("'+table+'")')]
            rows = []
            for row in c.execute('SELECT * FROM "'+table+'"'):
                row = list(row)
                # Only rowversions created for v1.2 seed rows are nondeterministic.
                new = table == 'cfg__ConfigurationManagementPolicies' or (table == 'mst__Permissions' and row[cols.index('Code')].startswith('platform.configurations.')) or (table == 'mst__PermissionMatrixMetadata' and row[cols.index('ResourceCode')]=='configurations')
                if new:
                    for col in ('RowVersion','MatrixRowVersion'):
                        if col in cols:
                            row[cols.index(col)] = '<random rowversion>'
                rows.append(tuple(row))
            data[table] = sorted(rows, key=repr)
        return objects, data

def main():
    if WORK.exists():
        raise FileExistsError(WORK)
    WORK.mkdir()
    checks = []
    def check(name, condition):
        if not condition:
            raise AssertionError(name)
        checks.append(name)
    def refuses(name, action):
        try:
            action()
        except (ValueError, FileExistsError):
            checks.append(name)
        else:
            raise AssertionError(name)
    try:
        baseline = hashlib.sha256((BASE/'KlopPlatform.db').read_bytes()).hexdigest()
        snapshot = hashlib.sha256((ROOT/'KlopPlatform.db').read_bytes()).hexdigest()
        rebuilt = WORK/'rebuilt'
        rebuilt.mkdir()
        build.build(BASE,rebuilt/'KlopPlatform.db')
        expected_objects, expected_data = logical(ROOT/'KlopPlatform.db')
        actual_objects, actual_data = logical(rebuilt/'KlopPlatform.db')
        check('all_sqlite_master_objects', expected_objects==actual_objects)
        check('all_table_rows', expected_data==actual_data)
        check('schema_json', json.loads((ROOT/'schema_definition.json').read_text())==json.loads((rebuilt/'schema_definition.json').read_text()))
        check('seed_json', json.loads((ROOT/'seed_projection.json').read_text())==json.loads((rebuilt/'seed_projection.json').read_text()))
        check('rebuilt_validation',validate.validate(rebuilt/'KlopPlatform.db',BASE)['checks_passed']>=88)
        for name, sql in [
            ('inactive_permission_rejected', "UPDATE mst__Permissions SET IsActive=0 WHERE Code='platform.configurations.read'"),
            ('non_system_permission_rejected', "UPDATE mst__Permissions SET IsSystem=0 WHERE Code='platform.configurations.read'"),
            ('inactive_hold_rejected', "UPDATE mst__PermissionReadinessStatuses SET IsActive=0 WHERE Code='HOLD'"),
        ]:
            fixture = WORK/(name+'.db')
            shutil.copyfile(rebuilt/'KlopPlatform.db', fixture)
            with sqlite3.connect(fixture) as c:
                c.execute(sql)
            try:
                validate.validate(fixture,BASE)
            except AssertionError as exc:
                check(name,str(exc)=='exact_permission_metadata')
            else:
                raise AssertionError(name)
        before_db = (rebuilt/'KlopPlatform.db').read_bytes()
        refuses('existing_output',lambda:build.build(BASE,rebuilt/'KlopPlatform.db'))
        check('existing_db_preserved',(rebuilt/'KlopPlatform.db').read_bytes()==before_db)
        extra = WORK/'extra'; extra.mkdir()
        (extra/'schema_definition.json').write_text('preserve')
        refuses('existing_sidecar',lambda:build.build(BASE,extra/'KlopPlatform.db'))
        check('sidecar_preserved', (extra/'schema_definition.json').read_text()=='preserve' and not (extra/'KlopPlatform.db').exists())
        extra2 = WORK/'extra2'; extra2.mkdir()
        (extra2/'seed_projection.json').write_text('preserve')
        refuses('existing_seed_sidecar',lambda:build.build(BASE,extra2/'KlopPlatform.db'))
        check('seed_sidecar_preserved',(extra2/'seed_projection.json').read_text()=='preserve' and not (extra2/'KlopPlatform.db').exists() and not (extra2/'schema_definition.json').exists())
        race = WORK/'race'; race.mkdir()
        command = [sys.executable,'-B',str(ROOT/'build.py'),'--base',str(BASE),'--output',str(race/'KlopPlatform.db')]
        processes = [subprocess.Popen(command,stdout=subprocess.PIPE,stderr=subprocess.PIPE) for _ in range(2)]
        results = [p.communicate() for p in processes]
        check('concurrent_one_owner',sorted(p.returncode for p in processes)==[0,1] and any(b'FileExistsError' in err for _,err in results))
        check('concurrent_output_valid',logical(race/'KlopPlatform.db')==logical(ROOT/'KlopPlatform.db') and json.loads((race/'seed_projection.json').read_text())==json.loads((ROOT/'seed_projection.json').read_text()))
        bad = WORK/'bad-base'; shutil.copytree(BASE,bad)
        with (bad/'KlopPlatform.db').open('ab') as f:
            f.write(b'bad')
        wrong_output = WORK/'wrong-output'; wrong_output.mkdir()
        try:
            build.build(bad,wrong_output/'KlopPlatform.db')
        except ValueError as exc:
            check('wrong_checksum', 'checksum mismatch' in str(exc))
        else:
            raise AssertionError('wrong_checksum accepted')
        check('checksum_no_artifacts',not any(wrong_output.iterdir()))
        shutil.rmtree(bad); shutil.copytree(BASE,bad)
        with sqlite3.connect(bad/'KlopPlatform.db') as c:
            c.execute("UPDATE studio__Metadata SET Value='wrong' WHERE Key='studio_version'")
        dbhash = hashlib.sha256((bad/'KlopPlatform.db').read_bytes()).hexdigest()
        manifest = (bad/'SHA256SUMS.txt').read_text().replace(baseline,dbhash)
        (bad/'SHA256SUMS.txt').write_text(manifest)
        # Override pins solely to exercise the independent version check after checksum verification.
        original_manifest, original_db = build.BASE_MANIFEST, build.BASE_DB
        try:
            build.BASE_MANIFEST = build.git_blob((bad/'SHA256SUMS.txt').read_bytes())
            build.BASE_DB = dbhash
            refuses('wrong_version',lambda:build.verify_base(bad))
        finally:
            build.BASE_MANIFEST, build.BASE_DB = original_manifest, original_db
        check('source_db_unchanged',hashlib.sha256((BASE/'KlopPlatform.db').read_bytes()).hexdigest()==baseline)
        check('snapshot_db_unchanged',hashlib.sha256((ROOT/'KlopPlatform.db').read_bytes()).hexdigest()==snapshot)
        for name, report in [('report_database_refused',ROOT/'KlopPlatform.db'),('report_baseline_refused',BASE/'README.md')]:
            before = hashlib.sha256(report.read_bytes()).hexdigest()
            result = subprocess.run([sys.executable,'-B',str(ROOT/'validate.py'),'--report',str(report)],capture_output=True,text=True)
            check(name,result.returncode != 0 and 'Report must' in result.stderr and hashlib.sha256(report.read_bytes()).hexdigest()==before)
        print(json.dumps({'checks_passed':len(checks),'checks':checks,'tables_compared':len(actual_data),'sqlite_master_objects_compared':len(actual_objects)},indent=2))
    finally:
        shutil.rmtree(WORK)

if __name__ == '__main__':
    main()
