# Integrated self-hosted server stack

This directory brings the SampleMvcApp management application, PostgreSQL, CoreDNS, and Stalwart into one Docker Compose deployment. It is the intended path toward running the DNS and mail infrastructure on a host controlled by the operator rather than on the current Render web service.

**This is a deployment definition, not a running server.** It has not been launched or externally tested from this repository. Do not treat it as public DNS or working mail.

## What shares data

- The web container writes approved zone files and the generated CoreDNS Corefile inside the shared `./dns-config` directory.
- CoreDNS mounts those same paths read-only and serves DNS on host TCP/UDP port 53.
- PostgreSQL stores application accounts, domains, and DNS records in a persistent named volume.
- Stalwart stores its configuration and mail data in persistent named volumes.
- The application and Stalwart communicate on the private Compose network. Stalwart's setup listener is bound to host loopback only.

The app's publisher is configured only inside this self-hosted Compose definition. Both containers mount the whole DNS state directory (rather than a single bind-mounted file), so the publisher's atomic file replacements remain visible to CoreDNS. Do not copy these publisher settings to the existing Render service: Render does not share this deployment's filesystem with CoreDNS.

## Before starting

Use a Linux host that you control and that has Docker Engine and the Docker Compose plugin. For public service, the host must also have a stable public IP, provider permission for inbound and outbound TCP 25, and the ability to expose TCP/UDP 53. Public DNS needs parent-zone delegation and appropriate glue where required. Public mail needs a domain you control, correct MX/A/AAAA/PTR, SPF, DKIM, DMARC, and valid TLS.

Do not use this stack as a substitute for domain registration or parent-zone delegation. It cannot create a globally recognised public TLD or give you control of a domain that has not been delegated to you.

## Configure secrets

Create a deployment-specific environment file alongside this Compose file. At minimum set a strong unique `POSTGRES_PASSWORD`. Configure the Auth0 values and owner subject before exposing the management application to anyone. Keep the environment file out of Git and restrict its permissions.

PostgreSQL has a `pg_isready` health check, and the web container waits for the database to become healthy before starting. Database migrations are deliberately opt-in: for a fresh installation, set `APPLY_DATABASE_MIGRATIONS=true` for the first start so the app applies its reviewed EF Core migrations, then set it back to `false` after the migration completes. Keep it false for normal restarts unless you have reviewed and intentionally approved a new migration. The web readiness endpoint reports `not_ready` while migrations remain pending.

The web application uses port 8081 by default. Stalwart's bootstrap wizard is exposed only at `127.0.0.1:8082`; access it locally on the host or through an SSH tunnel. Never publish the bootstrap port to the internet.

## Start and verify locally

From this directory on the Linux host:

```sh
docker compose config
APPLY_DATABASE_MIGRATIONS=true docker compose up -d --build
docker compose ps
docker compose logs --tail=100 web authoritative-dns database stalwart
```

After the first migration-enabled start completes, change `APPLY_DATABASE_MIGRATIONS=false` in the environment file and recreate the web container. Check the web health endpoint locally at `http://127.0.0.1:8081/health`. Check database readiness at `http://127.0.0.1:8081/ready`; it must report `ready`, `connected`, and `current`. Check CoreDNS logs and its readiness endpoint from inside the Compose network before considering DNS publication operational.

The initial Corefile at `./dns-config/Corefile` intentionally serves no customer zones. The `./dns-config/zones` directory is shared with CoreDNS. The application publisher can replace it after the database contains domains that pass every publication gate. The parent-zone nameserver delegation verifier is implemented, but it can only prove delegation when correct parent-authoritative server IPs and expected child nameservers are configured. No such public delegation is currently available for this deployment, so the publication gate remains closed. Do not bypass that gate to make a zone appear.


## Domain address verification

The portal's root-domain A-record check uses `EXPECTED_DOMAIN_IPV4`. Set it to the actual public IPv4 address assigned to the host that should answer for the domain. If it is unset or invalid, the check deliberately remains unverified; it no longer assumes Render's address. Do not set it to a private, loopback, or example address for a public deployment.

## Parent-zone delegation verification

The application now has a fail-closed parent delegation verifier. It sends non-recursive DNS NS queries directly to the configured parent-authoritative server IPs and compares the referral NS set with the exact configured authoritative nameserver set. It does not use a recursive resolver's cached NS answer as delegation proof.

Prefer `DNS_DELEGATION_PROFILES_JSON` when domains may belong to different parent zones. It is a JSON object keyed by each exact normalized child domain. Every domain must have its own parent server IP list and expected child NS list. Example only (the documentation IPs below are reserved and must be replaced with real values):

```json
{
  "alpha.example.com": {
    "parentServerIps": ["192.0.2.10", "192.0.2.11"],
    "expectedNameservers": ["ns1.alpha.example.com", "ns2.alpha.example.com"]
  },
  "beta.example.org": {
    "parentServerIps": ["198.51.100.10"],
    "expectedNameservers": ["ns1.beta.example.org", "ns2.beta.example.org"]
  }
}
```

The verifier selects an exact domain key only; it does not guess a parent zone or reuse a neighbouring domain's profile. Each profile must contain at least two distinct authoritative nameserver hostnames; a single-name-server profile, missing profile, malformed profile, or incomplete profile fails closed. This is a minimum redundancy check, not proof that the nameservers occupy separate failure domains or are publicly reachable. See [Authoritative DNS production readiness](../docs/AUTHORITATIVE_DNS_READINESS.md) for the deployment and verification requirements. The older `DNS_DELEGATION_PARENT_SERVER_IPS` and `AUTHORITATIVE_NAMESERVERS` settings remain as a compatibility fallback for a single-parent-zone deployment only; do not use that fallback for domains under different parent zones.

Parent server IPs must be independently obtained from the actual parent registry/authoritative infrastructure; do not guess them. They must be parent authoritative servers, not the child's nameserver IPs and not a recursive resolver. All configured parent servers must answer and agree on the exact NS set. Glue records and child nameserver host A/AAAA records must also be arranged with the registrar/registry where required.

Missing configuration, timeout, malformed response, missing/extra nameserver, or disagreement leaves verification false. The background verifier checks ownership-verified domains every ten minutes, refreshes successful proof timestamps, and clears the timestamp when a check fails. DNS zone publication continues to require that timestamp.

This code is a verification foundation, not a registrar integration. It does not create parent delegation, configure glue, register a domain, or prove public DNS service availability. A successful delegation query alone does not prove that our own nameservers are reachable or correctly serving the zone.

## Stalwart bootstrap

Stalwart starts independently and retains its configuration and mail data in named volumes. Follow the official Stalwart bootstrap process through the loopback-only setup listener. Configure a real hostname and a mail domain you control. Do not enable application-side Stalwart provisioning until the server is configured and its management API is secured and tested.

The Compose file publishes SMTP reception on TCP 25, SMTP submission on TCP 465 and 587, IMAP over TLS on TCP 993, POP3 over TLS on TCP 995, ManageSieve on TCP 4190, and HTTPS on TCP 443. Published ports alone do not prove that mail can be delivered. Verify provider port-25 policy, reverse DNS, TLS, DNS records, and real external send/receive before claiming the mail server is live.

## Important deployment limitations

- The web service currently uses the repository Dockerfile and runs database migrations only when the explicit `APPLY_DATABASE_MIGRATIONS` setting is enabled. Review and apply migrations deliberately; this Compose file does not silently enable automatic production migrations.
- CoreDNS and Stalwart are separate processes. The ASP.NET application does not launch or supervise either process.
- CoreDNS configuration reload and zone answers must be checked in its logs and with external UDP and TCP DNS queries.
- CI generates Corefile and zone fixtures through the production renderers and validates them with the pinned CoreDNS image. The runtime publisher also stages proposed zones and runs the pinned CoreDNS executable on temporary loopback ports before replacing active files. This is a syntax/startup preflight, not proof of public reachability, redundancy, parent delegation, or DNSSEC.
- The publisher currently uses an in-process lock. A single web replica is assumed; multiple web replicas require a cross-process lock or single-writer queue.
- The default Stalwart web listener on host port 443 and the web app on host port 8081 are not a complete HTTPS reverse-proxy arrangement. Add a hardened TLS reverse proxy and firewall policy before public exposure.
- No DNSSEC signing, registrar integration, nameserver glue workflow, or PTR management is included yet. The delegation verifier is present but is not a registrar integration and has not been validated against a real delegated public domain.
- Never expose PostgreSQL, the Stalwart bootstrap listener, or management APIs publicly without a deliberate security design.

## Current status

This directory is version-controlled deployment groundwork only. No Linux host, public IP, registered domain, nameserver delegation, or external mail delivery has been verified. The current Render service remains unchanged and is not part of this stack.


## PostgreSQL version and migration safety

The self-hosted Compose database uses the PostgreSQL 18 official image to match the major version of the existing Render PostgreSQL instance. PostgreSQL 18's official image uses the version-specific data directory `/var/lib/postgresql/18/docker` and declares `/var/lib/postgresql` as its volume, so the named volume is mounted at that parent directory. Do not change this mount back to `/var/lib/postgresql/data` for PostgreSQL 18.

Matching major versions avoids an unnecessary major-version upgrade during the initial move, but it does not make the Render database volume directly reusable. When migration is approved, take a verified logical backup from Render and restore it into the self-hosted PostgreSQL 18 instance; validate row counts, schema/migrations, application readiness, and a separate recoverable backup before switching application traffic. Keep Render running and unchanged until the restored copy is verified. Never copy a live PostgreSQL data directory between providers or major versions as a substitute for a database backup/restore.


## Render PostgreSQL 18 backup and migration runbook

The current Render database is a separate PostgreSQL 18 instance. Its Free plan does not receive Render-managed logical exports. Before any migration or expiry-related action, create and verify an independent logical backup using PostgreSQL 18 client tools from a machine that can reach the database. Render's external database URL is a credential: never commit it, paste it into chat, or put it in this repository.

### Create and verify the backup

1. In the Render Dashboard, open the existing `samplemvcapp-db` database and copy its **External Database URL**. Do not change its IP allowlist merely for convenience; connect only from a trusted machine/network you control.
2. Install PostgreSQL 18 client tools (`pg_dump`, `pg_restore`, and `psql`) on that machine.
3. In a private terminal session, read the URL without echoing it and export it for the current shell:

   ```sh
   read -rsp "Render external database URL: " RENDER_DATABASE_URL
   echo
   export RENDER_DATABASE_URL
   ```

4. Create a custom-format dump in a private directory outside the Git repository:

   ```sh
   umask 077
   mkdir -p "$HOME/database-backups"
   BACKUP_FILE="$HOME/database-backups/samplemvcapp-render-$(date -u +%Y%m%dT%H%M%SZ).dump"
   pg_dump --format=custom --no-owner --no-privileges --file="$BACKUP_FILE" "$RENDER_DATABASE_URL"
   ```

5. Verify the archive can be read and record a checksum:

   ```sh
   pg_restore --list "$BACKUP_FILE" >/dev/null
   sha256sum "$BACKUP_FILE"
   ```

6. Copy the dump to a second secure location, preferably encrypted and separate from the machine holding the first copy. Keep the checksum with it. Do not upload database dumps to this public Git repository.

If the connection fails, stop and inspect the Render database's connection details and IP allowlist. Do not expose credentials in logs or chat. A successful `pg_dump` and `pg_restore --list` verify archive readability, not yet a successful restore.

### Restore test on the independent PostgreSQL 18 host

1. Start a separate, empty PostgreSQL 18 target database. Do not restore over the live Render database and do not point the restore at a database containing customer data.
2. Restore into that empty target using the private target connection string:

   ```sh
   pg_restore --verbose --no-owner --no-privileges --dbname="$SELF_HOSTED_DATABASE_URL" "$BACKUP_FILE"
   ```

3. Verify the restored schema and application data, run the application's readiness endpoint, and confirm EF Core migrations are current. Compare important table row counts and test customer sign-in, domain listing, and DNS-record management.
4. Take a second backup of the restored target and test that archive too.
5. Only after a successful restore and application test should a separately approved cutover plan be considered. Keep the Render database intact until the new host has been verified and the rollback window has passed.

The dump/restore operation is a logical migration between PostgreSQL instances; do not copy Render's underlying database files or named volumes. Never enable production cutover, alter Render settings, or delete the source database as part of this runbook without explicit approval.


## Runtime DNS publication guard

When `DNS_COREFILE_PATH` is configured, the web application stages the complete proposed zone set in a temporary directory and starts the pinned CoreDNS executable against it using loopback-only, temporary listener ports. The publisher waits for CoreDNS's `/ready` endpoint before writing any active zone or Corefile. If the executable is missing, the Corefile or a zone cannot load, or CoreDNS does not become ready, reconciliation fails closed and the active configuration is left unchanged.

The application Docker image includes the same pinned CoreDNS 1.12.0 binary used by the authoritative-DNS container. CI also runs an integration test that launches this validator against a zone generated by the application's production DNS renderer. Set `DNS_COREDNS_EXECUTABLE` only when the binary is installed at a different path. The validator is a syntax/startup preflight; it does not replace external authoritative DNS, delegation, redundancy, or end-to-end query tests.
