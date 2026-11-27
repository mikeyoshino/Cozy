# Cozy

Nightlife discovery platform — find venues, see which artists play where, buy and resell tickets,
and hang out in genre-based communities.

| Part | Stack | Path |
|------|-------|------|
| Customer API | .NET 10, Clean Architecture, MediatR, FluentValidation, EF Core/PostgreSQL | `src/server/Cozy.Api` |
| Club API | ASP.NET Core, store authorization | `src/server/Cozy.Club.Api` |
| Club web | Blazor Web App, server-side rendering | `src/web/Cozy.Club.Web` |
| Mobile — user | .NET MAUI (XAML) | `src/mobile/Cozy.User.App` |
| Mobile — store | .NET MAUI (XAML) | `src/mobile/Cozy.Store.App` |
| Shared mobile core | .NET MAUI class library | `src/mobile/Cozy.Mobile.Shared` |

The customer app uses native MAUI for Feed, Radar, bookings and startup. Android device coverage and remaining platform checks are recorded in the [mobile verification record](docs/features/mobile-native-migration/DEVICE-VERIFICATION.md).

Architecture decisions live in [`docs/00-architecture-overview.md`](docs/00-architecture-overview.md).

## Quick start (backend)

```powershell
docker compose up -d postgres    # PostGIS 17 — localhost:5432, cozy/cozy
dotnet run --project src/server/Cozy.Api
```

- OpenAPI document: `GET /openapi/v1.json`
- Health: `GET /health/live`, `GET /health/ready`
- Auth smoke test: `POST /api/v1/auth/otp/verify` with `{"phoneNumber":"+66890000001","otpCode":"123456"}`

The customer API applies EF migrations and seeds demo data on first run in Development.

For the optional self-hosted Compose stack, including the APIs, worker and Grafana, see the
[observability quick start](docs/observability/overview.md).

## Run the club applications

Start these commands in separate terminals. The local launch profiles use port 5181 for the club API and HTTPS port 7017 for the website.

```powershell
dotnet run --project src/server/Cozy.Club.Api --launch-profile http
dotnet run --project src/web/Cozy.Club.Web --launch-profile https
```

The landing page and `GET /health/live` work before configuring an identity provider. The club API uses the same PostgreSQL database as the customer API. Run the customer API in Development once to apply the migrations before exercising database-backed club actions.

Artist uploads use the server account's local application data directory under `Cozy/ArtistMedia`. Set `ArtistMedia__Root` on both APIs to the same absolute directory to override it. The club API needs write access and the customer API needs read access. Back up this directory alongside PostgreSQL, which stores each image's relative media path.

| Host | Routes |
|------|--------|
| Customer API | Existing customer routes, including venue and schedule reads, ticket purchases and OTP |
| Club API | `GET /api/v1/club/me`, `POST /api/v1/club/venues`, `POST /api/v1/club/venues/{venueId}/gigs`, `POST /api/v1/club/ticketing/check-in` |

The three store write operations moved from the customer host. External store clients must use the club host, the new paths and a club access token.

### Register a venue

Open `/onboarding` from the landing page to create a club account and its first venue. Returning owners can use `/account/sign-in`. Run the database migrations before registering. Local club sessions use the ASP.NET Core Data Protection key ring. When running multiple instances, share the Club API key ring across its replicas and the Club Web key ring across its replicas.

For place search and draggable map pins, configure the browser key on Club Web. Enable Maps JavaScript API, Places API (New), and Geocoding API in Google Cloud, and restrict the key to your website origins and those APIs.

```powershell
dotnet user-secrets set "GoogleMaps:BrowserKey" "<browser key>" --project src/web/Cozy.Club.Web
dotnet user-secrets set "GoogleMaps:MapId" "<map ID>" --project src/web/Cozy.Club.Web
```

The location dialog also accepts an address and coordinates when the map is unavailable.

### Enable organization sign-in

Register the Blazor website as a confidential OpenID Connect client with authorization code and PKCE. Register its local redirect URI `https://localhost:7017/signin-oidc`. Configure the provider to issue a JWT access token for the club API with a GUID `sub` corresponding to the Cozy user ID, the `Store` role, and the club audience. For an existing venue the GUID must match its owner.

| App | ASP.NET Core configuration |
|-----|----------------------------|
| Club API | `ClubAuth:Authority` (HTTPS issuer), `ClubAuth:Audience` (default `cozy.club`), `ConnectionStrings:Cozy` |
| Club Web | `ClubAuth:Authority`, `ClubAuth:ClientId`, `ClubAuth:ClientSecret` (secret store), `ClubAuth:Scope` (default `cozy.club`), `ClubApi:BaseUrl` (HTTPS in deployment) |

Use project-specific user secrets for local credentials and deployment configuration for hosted environments. The web server calls the club account endpoint with the access token before creating its session cookie. The customer OTP signing key belongs to the customer API.

### Local API smoke test

From PowerShell, create a short-lived development token, then start or restart the club API so it loads its development JWT settings. This tests the API independently of browser sign-in.

```powershell
$clubToken = dotnet user-jwts create --project src/server/Cozy.Club.Api --name 00000000-0000-4000-8000-000000000001 --role Store --audience cozy.club --valid-for 10m --output token
Invoke-RestMethod http://localhost:5181/api/v1/club/me -Headers @{ Authorization = "Bearer $clubToken" }
```

## Build & test

```powershell
dotnet build Cozy.sln
dotnet test Cozy.sln
```

## Layout

```
src/server/Cozy.Api.Shared/Controllers/              ApiControllerBase (thin controllers -> ISender)
src/server/Cozy.Api/Features/<Slice>/                customer HTTP controllers
src/server/Cozy.Club.Api/Features/<Slice>/           club HTTP controllers
src/web/Cozy.Club.Web/                              Blazor club website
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
{ "success": false, "code": 1100, "message": "The requested venue was not found.", "data": null }
```

Read [`docs/02-adding-a-feature.md`](docs/02-adding-a-feature.md) before adding a use case and
[`docs/01-naming-conventions.md`](docs/01-naming-conventions.md) before naming anything.
