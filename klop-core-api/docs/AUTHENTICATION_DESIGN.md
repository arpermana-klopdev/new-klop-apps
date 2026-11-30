# Authentication design

## Implemented

The private service API accepts `X-API-Key` using a custom ASP.NET Core
authentication handler. Keys use the local format
`kcp_<32-hex-identifier>_<base64url-256-bit-secret>`. Only SHA-256 secret hashes,
public identifiers, and lifecycle metadata are stored. Hash comparison uses
`CryptographicOperations.FixedTimeEquals`. Missing, malformed, invalid,
inactive, expired, or revoked credentials do not authenticate; credential
store database exceptions fail closed.

The only seeded identities are service accounts `KLOP_PLATFORM_APP` of type
`APPLICATION` and `KLOP_CORE_ADMIN` of type `ADMIN`. No operational key is
seeded or committed. `scripts/provision-local-api-key.ps1` provisions a
Development key into the ignored runtime SQLite database and prints it once.
The API never returns the key hash or secret.

## Deployment prerequisites / HOLD

Only the Platform API is an authorized external caller. Enforce private network
boundaries and HTTPS at deployment; an API key alone does not establish caller
network identity. Development and Production credentials must be independent.
Production provisioning, rotation operations, and credential endpoints are not
implemented in this foundation.
