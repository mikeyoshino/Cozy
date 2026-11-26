# Home feed operations

## Local execution

The customer API, platform management web and media worker are separate processes. PostgreSQL must be available. Start the broker with `docker compose up -d rabbitmq`.

Set these values using environment variables or user secrets, rather than committing deployed credentials:

| Process | Configuration | Purpose |
|---|---|---|
| API and worker | `ConnectionStrings__Cozy` | Same PostgreSQL database |
| API and worker | `Media__Root` | Same absolute persistent media directory |
| Worker | `Media__RabbitMq` | AMQP connection URI |
| Web | `PlatformApi__BaseUrl` | Customer API URL for platform management |
| API | `Jwt` settings | Existing signing/issuer/audience configuration |
| API | `PlatformAdmin:Credentials` | Provisioned admin password hashes; see admin setup below |

Apply migrations with `dotnet ef database update --project src/server/Cozy.Infrastructure --startup-project src/server/Cozy.Api`. Development API startup also applies migrations through the existing initializer. Production must migrate explicitly.

Run each in a separate terminal:

```powershell

dotnet run --project src/server/Cozy.Api --urls http://0.0.0.0:5186

dotnet run --project src/server/Cozy.Workers.Media

dotnet run --project src/web/Cozy.Club.Web

```

Open `/admin/login` on the web app for platform moderation. Venue login does not grant admin access. Android emulator accesses the host API through `http://10.0.2.2:5186`; keep the configured Google Maps key local.

## Delivery and storage

Original uploads reside at `staging/{id}/source`; variants at `processed/{id}/1/{thumbnail|medium|large}.webp`. Store only keys/metadata in PostgreSQL. The authorized API `/api/v2/media/{id}/{type}?version=1` delivers variants. It deliberately uses private/no-store caching so removal is immediately effective on subsequent requests. Never mount the whole media volume as a public static directory.

Queue names: `media.image.process`, `media.image.dead`, `media.image.results`. The worker consumes result events to reconcile posts; external subscribers can bind their own durable queues. Publication also reconciles directly against persisted media status. The outbox/lease reconciliation means an unavailable broker delays images without losing explicit publication intent. Monitor queue age, failed jobs, processing time, disk space, outbox backlog and worker errors.

Cleanup runs once per minute, up to 50 eligible asset rows plus 100 abandoned temporary files older than 24 hours. Unattached expired or Deleted assets are purged, with `PurgedAt` preventing repeated selection. Removed posts retain media for moderator restoration. Source staging for attached posts is retained with the post for recovery; account/evidence retention policies require deployment configuration. Do not manually requeue invalid image failures; replace the image. Transient failures can be retried with reason/current version through the admin screen.

## Verification commands

```powershell

dotnet build tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj

# COZY_TEST_POSTGRES enables isolated, real PostgreSQL integration databases.

dotnet tests/Cozy.Api.UnitTests/bin/Debug/net10.0/Cozy.Api.UnitTests.dll -class '*Feed*' -class '*MediaAssetTests' -class '*ImageProcessorTests' -class '*LocalFileStorageTests' -class '*PostPublicationTests' -class '*PlatformAdminAuthTests'

python tests/integration/home_feed_social.py
python tests/integration/home_feed_media.py

python tests/visual/native_mobile.py --help

```

The HTTP media smoke requires `requests` and `Pillow`, an API in Development with existing test OTP behavior, RabbitMQ and the worker. `COZY_API_URL` overrides its localhost URL. Never run development OTP test scripts against production. The browser suite uses controlled responses to test error/retry UI; it complements actual device/API testing rather than replacing it.

The former 32-flow browser runner exercised the archived WebView with controlled responses. For current Android evidence, use the [native device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md).

## Deployment acceptance

Back up/restore database plus media volume as one recoverable set. Keep broker storage persistent; leases/outbox recover messages if broker queues are lost. Configure durable Data Protection keys, private network access, HTTPS, non-default RabbitMQ credentials, process restart supervision and disk/queue monitoring in the target environment. Production throughput and restore drills are not established by local emulator tests.

## Platform administrator provisioning

The back office is `/admin/login` and `/admin/feed` in Cozy.Club.Web. Configure `PlatformApi:BaseUrl` with the customer Cozy.Api origin. HTTPS is required for the secure session cookie. Tokens remain in a server-side memory cache; sessions expire after 25 minutes and a Web restart requires signing in again. A multi-instance deployment needs sticky sessions or a shared session-store implementation.

Platform administration uses an existing database `User` with `Role = Admin`, provisioned out of band by an authorized operator. Venue owners, Store accounts, and Club roles do not receive this permission. There is no default administrator or password. The MVP customer OTP endpoint rejects Admin identities because its OTP provider is not implemented.

Configure the API through user secrets or the deployment secret store:

```text

PlatformAdmin:Credentials:0:UserId = existing-admin-user-guid

PlatformAdmin:Credentials:0:PasswordHash = iterations.base64Salt.base64Hash

```

Hashes use PBKDF2-HMAC-SHA256, a random salt of at least 16 bytes, a 32-byte derived key, and 210000–2000000 iterations. For example, generate a hash locally without displaying the password:

```python

import base64, getpass, hashlib, secrets

password = getpass.getpass('Administrator password: ')

salt = secrets.token_bytes(16)

digest = hashlib.pbkdf2_hmac('sha256', password.encode(), salt, 600000, 32)

print('600000.' + base64.b64encode(salt).decode() + '.' + base64.b64encode(digest).decode())

```

POST `/api/v1/admin/auth/login` accepts `phoneNumber` and `password`, checks the stored Admin identity and configured hash, and rate-limits attempts. API moderation rechecks database role on every request. Web forms use antiforgery validation and an encrypted HttpOnly/Secure cookie containing only an opaque session identifier, not an API token.


The existing customer OTP provider is a development stub; integrate a verified production OTP provider before enabling real customer authentication. Admin identities are explicitly blocked from that stub and use separately provisioned password credentials.
