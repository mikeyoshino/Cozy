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
- Email signup/login: `POST /api/v1/auth/email/register` or `/api/v1/auth/email/login` with `{"email":"member@example.com","password":"a long password"}`. New passwords require 12–128 Unicode code points; passwords are never trimmed.
- Phone signup: `POST /api/v1/auth/otp/request` with `{"phoneNumber":"+66890000001","purpose":"signup"}`, then `POST /api/v1/auth/otp/verify` with `{"challengeId":"<returned GUID>","otpCode":"<delivered code>"}`. Signup requires an explicit country code. Use purpose `login` only for an existing phone account; login never creates an account.
- Development explicitly configures `Authentication:Otp:Provider=DevelopmentMock`, returning `developmentCode` (`123456`). Without that provider, SMS is unavailable; configuring this mock outside Development fails startup. Codes expire after five minutes, requests share a 60-second phone cooldown, and five incorrect attempts lock the challenge. Legacy phone/code-only verification requests are rejected.

The customer API applies EF migrations and seeds demo data on first run in Development.
The email/OTP migration preserves existing phone identities. Downgrading it is refused while email-only accounts exist, rather than fabricating phone numbers.

## Native customer authentication

After the existing splash, the customer app restores a valid session or shows native login.
Email identifiers continue to password login; phone identifiers continue to OTP verification.
Signup offers email/password or phone/OTP. Network failures retain credentials for retry;
logout and invalid sessions return to login without leaving the previous account's navigation accessible.
The development-code banner is shown only when the API returns `developmentCode`.

Reusable `CozyText`, `CozyEmail`, `CozyPhone`, `CozyPassword`, and `CozyOtp` controls live in
`src/mobile/Cozy.User.App/Controls/Inputs`. They share two-way `Text`, labels, helper/error text,
enabled/read-only state, maximum length, and return commands. Typography and scalable field/button
dimensions are centralized in `Resources/Styles/CozyInputStyles.xaml`; password visibility and
current/new-password autofill intent remain configurable. OTP uses one native six-digit editor.
Authentication copy has neutral English and Thai resources.

For an isolated Android preview, build with `-p:ApplicationId=com.cozy.user.authtest`
and `-p:CozyApiBaseUrl=http://10.0.2.2:5082` against a separately started preview API.
The native runner supports `COZY_NATIVE_PACKAGE`, `COZY_NATIVE_OUTPUT`, and
`--flow auth`, `--flow auth-inputs`, `--flow auth-phone`, or `--flow auth-lifecycle`.
The lifecycle flow starts signed out at normal system font size, exercises email authentication,
then changes font size after logout and restores the original setting. Do not clear the main app's data to test login.
Real SMS delivery and iOS/password-manager acceptance require their own configured environments.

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

Mobile: Feed, Radar, Profile and Community's Chat/Friends/Party screens are wired
to the API. Social includes saved music preferences, consent-based direct chat,
private images, read receipts and host-approved parties. The native conversation
uses sky-blue outgoing bubbles on Cozy's dark background. Marketplace remains
outside this Social change — see [`docs/04-mobile-setup.md`](docs/04-mobile-setup.md).

Social deployment still needs external FCM/APNs credentials and platform
qualification. The isolated 10,000-connection attempt did not pass its startup
gate; no production capacity claim is made. See the
[operational runbook](docs/observability/runbook.md) for configuration and capacity
acceptance boundaries.

Every slice lives under `Features/<Slice>/` in each project, so one feature is always at the same
path — see [`docs/03-feature-map.md`](docs/03-feature-map.md).

Every endpoint answers with the same envelope:

```json
{ "success": true, "data": { } }
{ "success": false, "code": 1100, "message": "The requested venue was not found.", "data": null }
```

Read [`docs/02-adding-a-feature.md`](docs/02-adding-a-feature.md) before adding a use case and
[`docs/01-naming-conventions.md`](docs/01-naming-conventions.md) before naming anything.
