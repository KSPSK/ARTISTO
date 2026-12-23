# ARTISTO

### PSE VU Project
## Application video

📹 [Check it out here!](https://youtu.be/OWMBjn6lk7w)

## Live Application

🌐 [Visit ARTISTO](https://artisto-gxta.onrender.com)

The application is hosted on Render using Docker and a Neon PostgreSQL database.

The free hosting instance may take a moment to wake up after inactivity.

## Continuous Deployment

ARTISTO uses GitHub Actions for continuous integration and Render for continuous deployment.

Every push to the main branch triggers automated checks:
- Backend tests
- Frontend tests
- Combined code coverage reporting
- Prettier formatting checks

Render automatically builds and deploys the latest version after all CI checks pass.

For more information, see [Deployment Guide](DEPLOYMENT.md).

## Project Description and Goals

**ARTISTO** is an online marketplace designed to connect artists and buyers in one accessible platform.

Our goal is to make it easy for **buyers to discover and purchase artwork that matches their preferences**, while giving **artists a place to showcase their work, reach potential customers, receive commissions, and create new sources of income**.

The platform aims to simplify the process of discovering, buying, selling, and commissioning creative work while building a community around art and creativity.

## Team

**Product:** Artisto **Team:** Artisto **Team leader:** Osvaldas Valuckas

* **Osvaldas Valuckas** (KSPSK) - Team Leader, Fullstack
* **Adomas Pimpė** (Adamm0212) - Backend
* **Adomas Riepšas** (AdomasHax0R) - Frontend
* **Matas Malunavičius** (Malunkeee) - Fullstack
* **Matas Liudvinavičius** (matasliu) - Backend

## End-to-end scenario

Geronimo is an artist struggling to promote and sell his work online. He creates an Artisto account, sets up his creator profile, and uploads photos of one of his artworks. He adds a title, description, category, price, and local-pickup option, then publishes the listing.

A buyer discovers Geronimo’s artwork through Artisto’s marketplace, opens the product page, and sends Geronimo a message with a question. After Geronimo replies, the buyer chooses **Buy Now** and places a local-pickup order. They meet, confirm that the artwork has been handed over and received, and the order is marked as completed. The buyer can then leave Geronimo a review, helping other buyers trust his profile.

## MVP Roadmap

The planned Alpha, Beta, and Final releases are described in [ROADMAP.md](ROADMAP.md).

## Tech Stack

**Backend:** C# / ASP.NET Core
**Frontend:** React
**Database:** PostgreSQL

## Local setup

Requires the .NET 10 SDK, Node.js/npm, and a running PostgreSQL server. Create an empty database named `artisto` and use a database account with permission to create and alter its schema.

From PowerShell in the repository root, configure your local connection and start the application:

```powershell
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Port=5432;Database=artisto;Username=postgres;Password=YOUR_PASSWORD'
dotnet run --project ARTISTO.csproj
```

Replace the connection values with your local settings. Keep credentials out of committed files.

EF Core migrations run automatically before the application accepts requests. The first startup creates the schema; later startups apply pending migrations. Restarting with no pending migrations preserves existing listings and images. A migration failure is logged and stops startup.

## Health checks

The backend exposes two anonymous JSON health endpoints:

- `GET /health` — verifies both the application and PostgreSQL (`SELECT 1` with a 5-second timeout). Returns `200 OK` (`Healthy`) when PostgreSQL is reachable and `503 Service Unavailable` (`Unhealthy`) when the database connection is lost.
- `GET /health/live` — verifies that the application process is running (`200 OK` even if PostgreSQL is unreachable).

To verify both cases locally, start the app and call `GET /health` (`200 OK`), stop your local PostgreSQL service and call `GET /health` again (`503 Service Unavailable`), then restart PostgreSQL to confirm recovery (`200 OK`).

## Tests

To include PostgreSQL integration tests, configure a connection to a maintenance database using an account with `CREATE DATABASE` permission:

```powershell
$env:ARTISTO_TEST_POSTGRES = 'Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=YOUR_PASSWORD'
dotnet test ARTISTO.Tests/ARTISTO.Tests.csproj
```

PostgreSQL tests create and clean up their own temporary databases, including a check that startup creates the schema and a restart preserves a listing and its image. Without `ARTISTO_TEST_POSTGRES`, those tests are skipped.
