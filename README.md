# SampleMvcApp

ASP.NET Core MVC application targeting .NET 10 with Auth0 authentication and a customer portal foundation for hosted email services.

## Local development

```bash
dotnet restore
dotnet build -c Release
dotnet test Tests/SampleMvcApp.Tests/SampleMvcApp.Tests.csproj -c Release
dotnet run
```

## Configuration

Set the following values in the hosting platform. Never commit real credentials.

- `AUTH0_DOMAIN`: Auth0 tenant domain.
- `AUTH0_CLIENT_ID`: Auth0 application client ID.
- `AUTH0_CLIENT_SECRET`: Auth0 application client secret; use Secret Manager.
- `ADMIN_AUTH0_SUBJECT`: exact Auth0 `sub` claim for the single owner.
- `DATABASE_URL`: PostgreSQL connection URL, stored in Secret Manager.
- Or `ConnectionStrings__DefaultConnection` for a standard ADO.NET connection string.

Configure Auth0 callback and logout URLs for the active service hostname. For Cloud Run, use the deployed service URL and later the verified custom domain.

## Customer portal and PostgreSQL

The authenticated customer portal includes:
- Customer records linked to the authenticated Auth0 subject.
- Editable customer contact name, email, phone and company. The contact email does not change the Auth0 login identity.
- Domain records with lifecycle state, DNS-verification state and optional expiry date.
- Mailbox records scoped to customer-owned domains, including quota, usage and status.
- Owner-only read-only administration at `/admin`.

The existing migrations must be applied to the configured PostgreSQL database before using portal data. Apply migrations from a trusted deployment environment after reviewing the target database:

```bash
dotnet ef database update
```

Do not run migrations against production until the database backup and migration plan are confirmed. The app does not automatically migrate the database at startup.

## Cloud Run deployment

The Docker image listens on the Cloud Run-provided `PORT` environment variable (default 8080 for local container runs).

Example commands; replace placeholders with the actual project, region, Artifact Registry repository and image tag:

```bash
gcloud config set project PROJECT_ID
gcloud builds submit --tag REGION-docker.pkg.dev/PROJECT_ID/REPO/samplemvcapp:TAG
gcloud run deploy samplemvcapp \
  --image REGION-docker.pkg.dev/PROJECT_ID/REPO/samplemvcapp:TAG \
  --region REGION \
  --allow-unauthenticated \
  --set-env-vars AUTH0_DOMAIN=YOUR_AUTH0_DOMAIN,AUTH0_CLIENT_ID=YOUR_AUTH0_CLIENT_ID,ADMIN_AUTH0_SUBJECT=YOUR_OWNER_AUTH0_SUBJECT \
  --set-secrets AUTH0_CLIENT_SECRET=AUTH0_CLIENT_SECRET:latest,DATABASE_URL=DATABASE_URL:latest
```

Create the Secret Manager secrets and grant the Cloud Run service identity permission to access them before deployment. Do not pass secret values on the command line. Confirm the Auth0 callback URL, database connectivity and migration state before switching customer traffic.

Health endpoints:
- `/health`: process liveness.
- `/ready`: PostgreSQL connectivity readiness.

## Custom domain

After Cloud Run service deployment and domain ownership verification, create the mapping:

```bash
gcloud beta run domain-mappings create --service samplemvcapp --domain markallendb.org --region REGION
gcloud beta run domain-mappings describe --domain markallendb.org --region REGION
```

Use the DNS records returned by the domain-mapping describe command. Do not guess A, AAAA or CNAME values. DNS verification and certificate provisioning can take time.

## Current service integration limits

Domain DNS status and expiry are stored as portal metadata; automatic DNS lookup, registrar expiry synchronization and domain ownership verification are not connected yet. Mailbox records are not live email accounts. Mailbox deletion removes the app database record; password reset remains disabled until a mail-server integration is configured. Stalwart provisioning, SMTP/IMAP, inbound/outbound mail and Paystack billing are not connected.

## Security and operational notes

- Customer profile and mailbox operations are scoped to the authenticated customer.
- Profile and mailbox forms use antiforgery validation.
- Passwords are not stored or displayed by the portal.
- The owner policy compares the configured owner subject exactly; if it is unset, nobody receives owner access.
- Keep the existing Render service running until the Cloud Run service, database, Auth0 callback, custom domain and customer workflows have all been verified.