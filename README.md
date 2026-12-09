# SampleMvcApp

ASP.NET Core MVC application targeting .NET 10 with optional Auth0 Web App authentication.

## Local run
```bash
dotnet restore
dotnet build
dotnet run
```

## Auth0 configuration
Set these environment variables in the hosting platform:
- `AUTH0_DOMAIN`: Auth0 tenant domain, e.g. `tenant.region.auth0.com`
- `AUTH0_CLIENT_ID`: Auth0 application client ID

Configure the Auth0 Allowed Callback URL as `https://YOUR-HOST/callback` and Allowed Logout URL as `https://YOUR-HOST/`.

The application can start without Auth0 settings; the home and `/health` endpoints remain available, while login explains that Auth0 configuration is missing.

## Render
Create a Docker web service from this repository. Use the repository root as the Docker build context and `Dockerfile` as the Dockerfile path. Set `AUTH0_DOMAIN` and `AUTH0_CLIENT_ID` in the service environment.

Health endpoint: `/health`.

## Security notes
No credentials are committed. Logout is POST-only with antiforgery validation. Return URLs are restricted to local URLs. Only HTTPS profile-image URLs are rendered.
