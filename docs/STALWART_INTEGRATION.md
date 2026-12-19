# Stalwart mail-server integration

SampleMvcApp keeps customer, domain and mailbox metadata in PostgreSQL. Stalwart is a separate mail server that will own real mail accounts, message storage and SMTP/IMAP/JMAP services.

## Current implementation stage

- The application has a protected owner-only health check at `/admin/mail-server/status`.
- It checks Stalwart's anonymous `/healthz/ready` endpoint and reports whether the management API token setting is present.
- It does **not** create domains or accounts yet, and it never treats a database mailbox record as a live inbox.
- The management integration must use Stalwart's current JMAP management API at `/jmap/`. Do not use old REST provisioning examples from pre-0.16 releases.

## Render environment settings

Add these only after a Stalwart server has actually been deployed:

- `STALWART_BASE_URL`: HTTPS base URL, for example `https://mail.your-hostname.example`.
- `STALWART_API_TOKEN`: a dedicated Stalwart API key/token with only the permissions needed for domain and account provisioning.

Keep the token in Render Environment settings. Never commit it, put it in a URL, or send it in chat. The current health check does not send or validate the token; it only reports whether the setting exists. A later JMAP connection check must validate it without exposing it.

## Hosting prerequisites

A production mail server needs a persistent host and storage independent of the web app. Stalwart's Docker deployment persists configuration under `/etc/stalwart` and mail data under `/var/lib/stalwart`. Keep both volumes persistent and back them up.

For public internet mail delivery, the host needs a static public IP, a mail hostname resolving to it, inbound and outbound TCP port 25, and control of the mail domain's DNS zone. Also plan TLS, MX, SPF, DKIM, DMARC, reverse DNS/PTR, monitoring and backups.

Render's current free web service is not the mail-server host. Do not deploy Stalwart into the existing web service or point any live MX records at an untested server.

## Safe provisioning sequence

1. Deploy Stalwart on a suitable persistent host and secure its setup/admin interface.
2. Create a dedicated, least-privilege API key in Stalwart.
3. Configure the two Render settings above and confirm the owner-only health check.
4. Add domain-ownership verification (a DNS TXT challenge). The existing Render A-record check is not proof of mail-domain ownership.
5. Provision the verified domain through Stalwart's JMAP `Domain/set` method.
6. Publish and independently verify the required MX, SPF, DKIM and DMARC records.
7. Only then create user accounts through JMAP `Account/set`, store the remote account ID, and mark the local mailbox active after Stalwart confirms creation.
8. Test inbound and outbound delivery before calling the mailbox live.

No domain purchase or DNS change is required for the current application-health-check stage. The reserved `example.com` test record must not be treated as a domain the customer owns.
