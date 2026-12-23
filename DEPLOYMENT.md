# Render + Neon demo deployment

The Dockerfile builds React with Node.js, publishes the .NET 10 backend, and
serves both from one ASP.NET Core process. Docker sets `SkipFrontendBuild=true`
because React is built separately. Normal `dotnet publish` still builds React.

## Render configuration

- Service type: Web Service
- Language: Docker
- Branch: `main`
- Auto-Deploy: After CI Checks Pass
- Live URL: https://artisto-gxta.onrender.com
- Region: Frankfurt (matching the Neon project)
- Root Directory: leave empty
- Dockerfile Path: `./Dockerfile`
- Docker Build Context Directory, if shown: `.`
- Instance Type: Free
- Docker Command: leave empty (the Dockerfile supplies the startup command)

Add these environment variables in Render:

| Key | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The Neon .NET connection string, with the real password and without surrounding quotes |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` |

Only enable the forwarded-headers setting behind the Render proxy: it allows
ASP.NET Core to recognize the original HTTPS request. Do not expose the
container directly to the internet with this setting enabled.

Keep database credentials in Render, not in Git or the Dockerfile. The app binds
to Render's `PORT` environment variable, defaulting to port 10000. It applies
database migrations at startup, so the first deployment creates the schema in
the selected Neon database. Existing local database data is not copied.

## Optional hosted monitoring

After deploying the token-protected endpoint, set `Monitoring__Token` (secret) and
`Monitoring__Enabled=true` together in Render. Follow the [monitoring setup](monitoring/README.md)
to generate the token and start the local dashboard. Neither setting is needed for health checks.

## Optional local Docker check

With Docker installed and running, execute from the repository root:

```powershell
docker build -t artisto-demo .
```

To run it locally, first set `ConnectionStrings__DefaultConnection` in your
terminal environment to a test database connection string, then run:

```powershell
docker run --rm -p 10000:10000 -e ConnectionStrings__DefaultConnection artisto-demo
```

Open http://localhost:10000 and test registration, login, creating a listing,
uploading an image, and refreshing a nested React route. Starting the container
also applies migrations to the supplied database.

## Demo limitations

Render Free can sleep while idle. Open the site before the presentation.
Images are stored in PostgreSQL, so use a small demo dataset.
Authentication encryption keys are not persisted by this setup: after a
container replacement or restart, users may need to sign in again. Persistent
key storage is a separate improvement for a longer-lived deployment.

References:
- https://render.com/docs/docker
- https://render.com/docs/web-services#port-binding
- https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer

## Continuous Deployment (CD)

The deployment pipeline is configured through Render's native GitHub integration.

1. Changes are merged into the main branch.
2. GitHub Actions runs automated tests and formatting checks.
3. Render waits for all CI checks to pass.
4. Render builds a new Docker image.
5. The application starts and applies pending database migrations.
6. The updated application becomes publicly available.

Failed CI checks prevent automatic deployment.

### Deployment verification

- Check the GitHub Actions workflow results.
- Open the Render Dashboard and review deployment events.
- Verify that the deployed commit matches the latest successful main branch commit.
- Open the live application and verify its functionality.
