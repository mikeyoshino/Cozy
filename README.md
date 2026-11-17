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
dotnet run --project src/server/Cozy.Api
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
src/server/Cozy.Api/Controllers/                     ApiControllerBase (thin controllers -> ISender)
src/server/Cozy.Api/Features/<Slice>/                <Slice>Controller.cs
src/server/Cozy.Contracts/Features/<Slice>/<UseCase>/  Command/Query + response + validator + route + error code
src/server/Cozy.Application/Features/<Slice>/<UseCase>/  handler
src/server/Cozy.Application/Abstractions/            IRepository<T> · IUnitOfWork · ports
src/server/Cozy.Domain/Features/<Slice>/             entities and invariants (no dependencies)
src/server/Cozy.Infrastructure/Features/<Slice>/     EF configuration
src/server/Cozy.Infrastructure/Persistence/          CozyDbContext, snake_case convention, EfRepository<T>

src/mobile/Cozy.Mobile.Shared/                      MAUI class library (API client, auth, design tokens)
src/mobile/Cozy.User.App/Features/<Slice>/          user app tabs: Feed · Radar · Community · Marketplace · Profile
src/mobile/Cozy.Store.App/Features/<Slice>/         store app tabs: Dashboard · Schedule · Scan · Posts · Venue
```

Mobile: Feed · Radar · Profile are wired to the API; Community/Marketplace wait for server
endpoints — see [`docs/04-mobile-setup.md`](docs/04-mobile-setup.md).

Every slice lives under `Features/<Slice>/` in each project, so one feature is always at the same
path — see [`docs/03-feature-map.md`](docs/03-feature-map.md).

Every endpoint answers with the same envelope:

```json
{ "success": true, "data": { } }
{ "success": false, "code": 1100, "message": "ไม่พบร้านที่ระบุ", "data": null }
```

Read [`docs/02-adding-a-feature.md`](docs/02-adding-a-feature.md) before adding a use case and
[`docs/01-naming-conventions.md`](docs/01-naming-conventions.md) before naming anything.
