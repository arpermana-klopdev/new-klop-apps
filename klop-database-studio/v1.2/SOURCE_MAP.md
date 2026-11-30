# Source reconciliation

Source commit `653d8ce8c89d212e74d52af5b359a16c46632bef`; working HEAD at implementation start `43c998604fedd960cbeec993e8e61bf186e958ee`. Git blob IDs below are from that checkpoint; all files remain unchanged.

| Source path | Git blob | Projection |
|---|---|---|
| klop-next-platform-api/database/migrations/v1.12/000_configuration_preflight_READONLY.sql | 7256bb9f059d41e51ce77b72480f7200f093c2eb | prerequisite/collision context only |
| klop-next-platform-api/database/migrations/v1.12/001_configuration_schema_APPROVAL_TEMPLATE.sql | ecc9eb9ec889785564d1bc7f13cef1534e76b9e5 | four tables, policy seeds, indexes, constraints and lifecycle triggers |
| klop-next-platform-api/database/migrations/v1.12/002_configuration_procedures_APPROVAL_TEMPLATE.sql | 73e1d84c0716b81f545de15baf837c6fdc8a9378 | procedure-only rules and proposed candidate, not executed |
| klop-next-platform-api/database/migrations/v1.12/003_configuration_permissions_APPROVAL_TEMPLATE.sql | d506093145b5e2b49512d363cc42394dc0083ab9 | eight exact permission definitions and HOLD metadata |
| klop-next-platform-api/database/migrations/v1.12/004_configuration_authorization_delta_APPROVAL_TEMPLATE.sql | 2860559655d5febddffbabe790c1e28c96b0eeb1 | held authorization changes, not executed |
| klop-next-platform-api/database/migrations/v1.12/005_configuration_postdeploy_READONLY.sql | 706080341ec96a649a672aa25648e47a2b40e9aa | proposed verification context only |
| klop-next-platform-api/database/security/v1.12_configuration_runtime_grants_READONLY.sql | 526367c4aa2936aa5391991a250040afb2e707e1 | security inspection context |
| klop-next-platform-api/database/security/v1.12_configuration_runtime_grants_APPROVAL_TEMPLATE.sql | f17b68cd1a3c598f9a9d08c22a1b15db391646be | grants remain HOLD |
| klop-next-platform-api/docs/CONFIGURATION_CATALOG.md | 20e361243aa69a547d03db199f6939ff5aec2f56 | safe catalog and target caveats |
| klop-next-platform-api/docs/SYSTEM_CONFIGURATION_V1_12.md | 8d5825cb5b8ffde0379e90ff844024e239c7dacc | lifecycle and authorization context |
| klop-database-studio/v1.1/KlopPlatform.db | 4417a70b56f147a763b0a163bb84f77300c5ba5a | exact input; SHA256 `2e52eaba8fab9e2b151d97633ab42199329545dce0f97864c4ca029b1ede4842` |
| klop-database-studio/v1.1/SHA256SUMS.txt | e2a2299fa70c09e9dba8497bcdce9a4e77becf2e | pinned manifest; validates all v1.1 inputs |
| klop-database-studio/v1.1/validate.py | a3e35613d638937e45ee44bfd1853464378ed598 | inherited tests adapted only for inventory counts |
| klop-database-studio/v1.1/seed_projection.json | 12e5525228583f5e000e70927906b819d31b69b6 | historical hypothetical grants and draft recipe retained |
| klop-database-studio/v1.1/schema_definition.json | 5462e02f1273d071a414008ba15e123fd30690c3 | prior schema inventory, preserved in DB |
| klop-database-studio/v1.1/build.py | f3c4820afee0244059c6c9f6028fe867bea6241c | prior build method |
| klop-database-studio/v1.1/README.md | c0edd2d4c43b46213dc530dd080a14b258047dd7 | baseline caveats |
| klop-database-studio/v1.1/SOURCE_MAP.md | b860ff97f8f51affbe7136e962a9df7bbcd893a7 | previous reconciliation |

`schema_definition.json` records actual local schema; `seed_projection.json` preserves the old hypothetical data alongside the new unassigned definitions. See README for distinctions between enforceable local approximations and procedure-only invariants.
