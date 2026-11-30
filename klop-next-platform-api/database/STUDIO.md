# Platform Database Studio (offline)

The preserved Studio packages moved from `klop-database-studio/` to
`klop-next-platform-api/database/studio/`. Their READMEs and source maps are
historical artifacts: old paths and commands in them refer to the original
location, not the current working directory. All files, including manifests,
builders and databases, are unchanged.

The latest design snapshot is `v1.2/KlopPlatform.db`. The root
`KlopPlatform.db` is the historical v1.0 snapshot; the CLI defaults to that
file, so **always pass `--db` explicitly**. These snapshots are offline SQLite
design projections, not runtime databases. Platform uses SQL Server via
SqlClient and has no runtime dependency on Studio; do not connect the API to
these files or apply them to SQL Server.

From the repository root, using Python 3:

```sh
studio=klop-next-platform-api/database/studio
python3 -B "$studio/studio.py" --db "$studio/v1.2/KlopPlatform.db" inspect
python3 -B "$studio/studio.py" --db "$studio/v1.2/KlopPlatform.db" validate
python3 -B "$studio/v1.1/validate.py"
python3 -B "$studio/v1.2/validate.py"
for dir in "$studio" "$studio/v1.1" "$studio/v1.2"; do
  (cd "$dir" && sha256sum -c SHA256SUMS.txt)
done
```

Alternatively, from `klop-next-platform-api/database/studio/`:

```sh
python3 -B studio.py --db v1.2/KlopPlatform.db inspect
python3 -B studio.py --db v1.2/KlopPlatform.db validate
```

Keep the committed snapshots intact. For local editing or rebuilding, copy the
entire Studio directory to a temporary or other untracked working directory;
preserving sibling versions is necessary for the builders and validators.
Pass the working copy's v1.2 database explicitly to the CLI. Its `apply`
command changes the selected database and creates a backup, so never use it
against a committed snapshot. To run the rebuild test safely from the
repository root:

```sh
work=$(mktemp -d)
cp -a klop-next-platform-api/database/studio "$work/studio"
python3 -B "$work/studio/v1.2/test_rebuild.py"
rm -rf "$work"
```

Rebuilt bytes can differ because of random rowversion placeholders. The
historical manifests identify the exact checked-in snapshots. Roll back this
relocation by reverting its PR; do not regenerate or rename the databases.
