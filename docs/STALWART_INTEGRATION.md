# Stalwart mail-server integration

SampleMvcApp keeps customer, domain and mailbox metadata in PostgreSQL. Stalwart is a separate mail server that will own real mail accounts, message storage and SMTP/IMAP/JMAP services.

## Current implementation stage

- The application has a protected owner-only health check at `/admin/mail-server/status`.
- It checks Stalwart's anonymous `/healthz/ready` endpoint and reports whether the management API token setting is present.
- The feature-gated JMAP client supports authenticated connection checks, domain creation, mailbox account creation and remote account deletion. Password reset is intentionally not exposed yet.
- Provisioning is disabled unless `STALWART_PROVISIONING_ENABLED=true`; the default is false.
- The client requires HTTPS, uses a Bearer API key, has a bounded request timeout, and returns success only when Stalwart returns a confirmed created identifier.
- The portal accepts a mailbox password only when provisioning is enabled, sends it to Stalwart over HTTPS, and never stores or logs it.
- The customer portal now supports explicit domain provisioning after TXT ownership verification, and mailbox provisioning after the domain has a confirmed Stalwart ID.
- Remote domain/account IDs and safe provisioning errors are stored in PostgreSQL. A mailbox becomes Active only after Stalwart returns a confirmed account ID.
- Creation retries query Stalwart first. Mailbox retry matching uses a `description` marker (not the Enterprise-only `externalId` field), preventing this app from creating duplicate accounts after an uncertain network response.
- Deletion of a provisioned mailbox calls Stalwart first and removes the local row only after Stalwart confirms the remote account was destroyed. Password reset remains unavailable until the credential-update flow is verified against the supported Stalwart version.
- The management integration must use Stalwart's current JMAP management API at `/jmap/`. Do not use old REST provisioning examples from pre-0.16 releases.

## Render environment settings

Add these only after a Stalwart server has actually been deployed:

- `STALWART_BASE_URL`: HTTPS base URL, for example `https://mail.your-hostname.example`.
- `STALWART_API_TOKEN`: a dedicated Stalwart API key/token with only the permissions needed for domain and account provisioning.
- `STALWART_PROVISIONING_ENABLED`: keep `false` until the server is deployed, secured and verified. Only then set `true`.

Keep the token in Render Environment settings. Never commit it, put it in a URL, or send it in chat. The health check does not send or validate the token; it only reports whether the setting exists. The JMAP client has a separate authenticated connection check and never returns or logs the token. The check is also disabled while the provisioning feature flag is false.

## Hosting prerequisites

A production mail server needs a persistent host and storage independent of the web app. Stalwart's Docker deployment persists configuration under `/etc/stalwart` and mail data under `/var/lib/stalwart`. Keep both volumes persistent and back them up.

For public internet mail delivery, the host needs a static public IP, a mail hostname resolving to it, inbound and outbound TCP port 25, and control of the mail domain's DNS zone. Also plan TLS, MX, SPF, DKIM, DMARC, reverse DNS/PTR, monitoring and backups.

Render's current free web service is not the mail-server host. Do not deploy Stalwart into the existing web service or point any live MX records at an untested server.

## Safe provisioning sequence

1. Deploy Stalwart on a suitable persistent host and secure its setup/admin interface.
2. Create a dedicated, least-privilege API key in Stalwart.
3. Configure the two Render settings above and confirm the owner-only health check.
4. Add a domain in the customer portal and complete its DNS TXT ownership challenge. The existing Render A-record check is not proof of ownership.
5. With provisioning enabled, use the portal's **Provision on Stalwart** action. The app checks for an existing domain before creating it and stores the returned remote ID.
6. Publish and independently verify the required MX, SPF, DKIM and DMARC records at the domain's DNS provider.
7. Create a mailbox with a customer-supplied password. The portal sends it directly to Stalwart; it does not save the password. Stalwart must confirm creation before the local mailbox becomes Active.
8. Test inbound and outbound delivery before calling the mailbox live. Remote deletion is performed before the local mailbox record is removed. Password reset remains disabled pending validation of the supported credential-update method.

The migration `20261220020000_AddStalwartRemoteIdentifiers` adds nullable Stalwart IDs and provisioning error fields. It is included in the code but must be applied to PostgreSQL before deploying this portal integration. Do not enable provisioning or configure a token while no real Stalwart server exists. No domain purchase or DNS change is required for the current work. The reserved `example.com` test record must not be treated as a domain the customer owns.
