# SampleMvcApp

ASP.NET Core MVC application targeting .NET 10 with Auth0 authentication and a customer portal foundation for hosted domain and email services.

## Hosting and deployment

The production service is hosted on Render and deploys from the GitHub `main` branch. Render is configured to build the repository's `Dockerfile`.

- Keep the Render web service's branch set to `main`.
- Work on a feature branch and open a pull request before merging changes into `main`.
- Render automatically deploys commits merged or pushed to `main`.
- The container listens on Render's `PORT` environment variable (default 8080).
- The `/health` endpoint reports process liveness; `/ready` checks PostgreSQL connectivity.

Do not use the Google Cloud Run instructions from older project notes. Google Cloud deployment is not part of the current hosting plan.

## Local development

```bash
dotnet restore
dotnet build -c Release
dotnet test Tests/SampleMvcApp.Tests/SampleMvcApp.Tests.csproj -c Release
dotnet run
```

## Configuration

Set these values in the Render service environment. Never commit real credentials.

- `AUTH0_DOMAIN`: Auth0 tenant domain.
- `AUTH0_CLIENT_ID`: Auth0 application client ID.
- `AUTH0_CLIENT_SECRET`: Auth0 application client secret.
- `ADMIN_AUTH0_SUBJECT`: exact Auth0 `sub` claim for the single owner allowed into `/admin`.
- `DATABASE_URL`: PostgreSQL connection URL, or use `ConnectionStrings__DefaultConnection`.
- `EXPECTED_DOMAIN_IPV4`: optional expected public IPv4 address for the domain A-record check. If unset or invalid, the check fails closed; no Render-specific address is assumed.

Configure Auth0 callback and logout URLs for the active hostname. Keep all secrets in Render environment variables, not in source control. If `ADMIN_AUTH0_SUBJECT` is unset, owner access is denied.

## Customer portal and PostgreSQL

The authenticated customer portal includes:
- Customer records linked to the authenticated Auth0 subject.
- Editable customer contact name, email, phone and company. Changing the contact email does not change the Auth0 login identity.
- Domain records with lifecycle state, DNS-verification state and optional expiry date.
- A read-only root-domain IPv4 DNS check against the explicitly configured `EXPECTED_DOMAIN_IPV4` target; it does not assume Render.
- Mailbox records scoped to customer-owned domains, including quota and usage fields.
- Owner-only administration at `/admin`, `/admin/customers`, `/admin/domains` and `/admin/mailboxes`.

The existing EF Core migrations must be applied to the configured PostgreSQL database before using portal data. Review the target database and take a backup before applying migrations. The application does not automatically migrate the database at startup.

## Domain and email integration status

Registrar synchronization, DNS ownership challenges and expiry synchronization are not connected yet. The customer portal includes a read-only root-domain IPv4 check against the explicitly configured `EXPECTED_DOMAIN_IPV4` target. If no valid target is configured, the check remains unverified. A passing check confirms only that the root name currently resolves to that IPv4 address; it does not prove domain ownership, check `www` CNAME records, or validate email DNS.

Mailbox entries are database records, not working mailboxes. SMTP/IMAP hosting, mailbox provisioning, password resets and outbound mail are not connected.

A free inbound-forwarding option to evaluate is Cloudflare Email Routing. It requires the domain to use Cloudflare DNS and a verified destination inbox. Enabling it changes MX and related email DNS records. Before enabling it, inspect and preserve any existing MX records and confirm that moving inbound email will not interrupt an existing mail provider. Forwarding is not a full mailbox and does not by itself provide outbound sending.

Do not mark a domain as email-ready or a mailbox as active until real DNS and message-delivery tests pass.

See [the staged email and independent hosting plan](docs/EMAIL_AND_INDEPENDENT_HOSTING_PLAN.md) for the agreed Outlook/Yandex contact setup, future Mailcow prerequisites, and safe migration sequence. This plan does not require purchasing a domain now.\n\n## Custom domain on Render

Add the root domain and `www` hostname to the Render service's Custom Domains settings, then configure DNS using the exact targets shown by Render.

Typical records for this service are:
- `www`: CNAME to `samplemvcapp-skq7.onrender.com`.
- Root/apex: use the DNS provider's ALIAS/ANAME or CNAME-flattening feature if supported; otherwise use the A-record target shown by Render (currently documented by Render as `216.24.57.1`).

DNS providers differ. Inspect existing records before changing anything, especially MX and TXT records used for email. Remove conflicting AAAA records only after checking the provider's current records and Render's instructions. After DNS changes propagate, verify both hostnames in Render and wait for TLS certificate issuance.

## Security and operational notes

- Customer profile and mailbox operations are scoped to the authenticated customer.
- Forms use antiforgery validation.
- Passwords are not stored or displayed by the portal.
- The owner policy compares the configured owner subject exactly; if unset, nobody receives owner access.
- Keep the existing Render service available until all changes have passed CI and the updated production deployment has been verified.


## Stalwart mail-server integration

The Stalwart integration foundation and deployment prerequisites are documented in [docs/STALWART_INTEGRATION.md](docs/STALWART_INTEGRATION.md). The owner-only connectivity check is available at `/admin/mail-server/status` after Stalwart is deployed and configured.
