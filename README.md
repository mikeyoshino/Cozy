# Cozy

Nightlife discovery platform — find venues, see which artists play where, buy and resell tickets,
and hang out in genre-based communities.

| Part | Stack | Path |
|------|-------|------|
| Backend API | .NET 10, Clean Architecture, MediatR, FluentValidation, EF Core/PostgreSQL | `src/server` |
| Mobile — user | .NET MAUI (XAML) | `src/mobile/Cozy.User.App` |
| Mobile — store | .NET MAUI (XAML) | `src/mobile/Cozy.Store.App` |
| Shared mobile core | .NET MAUI class library | `src/mobile/Cozy.Mobile.Shared` |

Architecture decisions live in [`docs/00-architecture-overview.md`](docs/00-architecture-overview.md).

## Quick start (backend)

```powershell
docker compose up -d postgres    # PostGIS 17 — localhost:5432, cozy/cozy
dotnet run --project src/server/projects/Cozy.Server
```

- OpenAPI document: `GET /openapi/v1.json`
- Health: `GET /health/live`, `GET /health/ready`
- Auth smoke test: `POST /api/v1/auth/otp/verify` with `{"phoneNumber":"+66890000001","otpCode":"123456"}`

The API creates the schema on first run in Development (`EnsureCreated`) and seeds a demo venue,
artist, gig, ticket type and post. Switch to EF migrations before the first shared environment.

## Build & test

```powershell
dotnet build Cozy.sln
dotnet test Cozy.sln
```

## Layout

```
src/server/features/<slice>/<use-case>/    contracts + handler + endpoint, colocated
src/server/platform/<cluster>/             shared infrastructure (http, persistence, identity, ...)
src/server/projects/Cozy.<Layer>/          csproj only — files come from features/ and platform/ via globs
```

Read [`docs/02-adding-a-feature.md`](docs/02-adding-a-feature.md) before adding a use case and
[`docs/01-naming-conventions.md`](docs/01-naming-conventions.md) before naming anything.
