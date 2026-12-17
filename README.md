# SampleMvcApp

ASP.NET Core MVC application targeting .NET 10 with Auth0 authentication and the first customer-portal foundation for hosted email services.

## Local run

```bash
dotnet restore
dotnet build -c Release
dotnet run
```

## Auth0 configuration

Set these environment variables in the hosting platform:
- `AUTH0_DOMAIN`: Auth0 tenant domain, e.g. `tenant.region.auth0.com`
- `AUTH0_CLIENT_ID`: Auth0 application client ID
- `AUTH0_CLIENT_SECRET`: Auth0 application client secret (keep it in Render environment variables; never commit the real value)

Configure the Auth0 Allowed Callback URL as `https://YOUR-HOST/callback` and Allowed Logout URL as `https://YOUR-HOST/`.

## Customer portal and PostgreSQL

The authenticated customer portal is available at `/portal` when PostgreSQL is configured. It currently includes:
- customer records linked to the authenticated Auth0 subject
- domain registration records with ownership checks and pending DNS status
- mailbox records associated with customer-owned domains, with a default 1 GB quota field
- EF Core schema migration in `Migrations/`

Set `DATABASE_URL` to a PostgreSQL connection URL or set `ConnectionStrings__DefaultConnection` to an ADO.NET connection string. Example format (placeholder only):

`postgresql://USER:PASSWORD@HOST:5432/DATABASE?sslmode=require`

Keep the actual database credentials in Render environment variables. Do not commit them.

Apply the schema from the project directory after the database is provisioned:

```bash
dotnet ef database update
```

Without a database connection, the app still starts and the portal displays a database-setup notice. The app does not automatically create a database or silently run migrations at startup.

**Important current limitation:** Domain and mailbox entries are database records only. DNS verification, Stalwart mailbox provisioning, inbound/outbound mail, Paystack subscriptions, and customer billing are not connected yet. Do not advertise mailbox records as working email accounts.

## Render

Create a Docker web service from this repository. Use the repository root as the Docker build context and `Dockerfile` as the Dockerfile path. Set the three Auth0 variables above in the service environment. Add `DATABASE_URL` only after a PostgreSQL database has been provisioned.

Health endpoint: `/health`.

## Security notes

No credentials are committed. Logout is POST-only with antiforgery validation. Return URLs are restricted to local URLs. Customer domain and mailbox queries are scoped to the authenticated account.
## Owner dashboard

The owner-only administration area is available at `/admin`. It currently provides read-only overview counts and lists for customer accounts, domains, and mailbox records. Access is protected by the `OwnerOnly` authorization policy: set `ADMIN_AUTH0_SUBJECT` to the exact Auth0 `sub` claim of the one owner account. The value must be configured as a Render environment variable; do not commit a real user identifier to the repository. If it is unset, no account is granted owner access. The admin navigation link is only a convenience; the server-side policy is the actual access control.

The first admin release is intentionally read-only. It does not yet modify customer records, provision mailboxes, verify DNS, connect to a mail server, or process payments. Counts and statuses reflect PostgreSQL records only.

### Current implementation roadmap

1. Configure and verify Auth0, PostgreSQL, and the owner subject in Render; apply the existing EF Core migration.
2. Complete customer portal account, domain, and mailbox workflows.
3. Add owner administration for customers, domains, and mailbox records, then add audited and confirmed administrative actions.
4. Integrate DNS verification and the selected mail-server provisioning API.
5. Add plans, Paystack billing, invoices, notifications, and support workflows.
6. Add readiness checks, audit logging, automated tests, and operational monitoring.
