# Bivzy API

The API hosts Bivzy Invoice endpoints and the Bivzy Hooks v1/Pro backend.

## Run locally

From the workspace root:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project .\bivzy-api\src\Bivzy.Api\Bivzy.Api.csproj
```

The API listens at `http://localhost:5009`. OpenAPI is available at
`/openapi/v1.json`. Development uses SQLite for both invoice data and Hooks
accounts, teams, subscriptions, permanent hook definitions, and Pro event
history.

## Invoice API

The invoice API is consumed by `bivzy-invoice` through `/api`. It provides
cookie-based registration/sign-in with CSRF protection, seller-profile sync,
and tenant-scoped invoice create/read/update/delete endpoints. Invoice totals
are calculated by the API from line items and seller/buyer states; the
client-supplied `totalAmount` is not trusted.

Invoice sessions are opaque 30-day HttpOnly cookies. The API stores only a hash
of each session token and isolates invoices and seller profiles by business
workspace. Browser origins must be allowlisted in `BivzyClients`, including
`https://invoice.bivzy.com`.

Invoice data currently uses the SQLite `ConnectionStrings:Invoices` database
(`App_Data/bivzy.db`). Production must place that file on persistent storage
with backups; this SQLite deployment is intended for a single API instance.

On Render, create a persistent disk and mount it at `/app/App_Data`. This
directory contains both the Invoice SQLite database and the ASP.NET Core Data
Protection keys. Without this disk, invoice data and authentication cookies
will be lost when the container restarts or redeploys.

## Hooks API

- `GET|POST|PUT|PATCH|DELETE /catch/{hookId}` captures up to 1 MiB per request.
- `GET|DELETE /api/hooks/{hookId}/events` reads or clears free/pro history.
- `WS /hubs/webhooks` uses `JoinHookGroup(hookId)` and sends
  `ReceiveWebhook` events.
- `/api/hooks/auth/*` provides account registration, sign-in, team lookup, and
  sign-out. The app uses opaque 14-day bearer sessions; token hashes, not
  bearer tokens, are persisted.
- `/api/hooks/teams/{teamId}/invitations` creates seven-day invite links.
- `/api/pro/hooks` creates and lists permanent custom URLs for an active Pro
  team. Pro history is retained for 30 days.
- `/api/hooks/billing/*` starts/cancels Razorpay subscriptions and reads
  entitlements. The Razorpay webhook signature is verified before processing.

Free history keeps the latest 50 events in the Hooks database and expires 24
hours after the hook's last incoming request. Pro request bodies are persisted
as bytes so the original payload can be replayed without text re-encoding.

## Production configuration

Non-development startup requires `ConnectionStrings__Hooks` for PostgreSQL.
Set Razorpay values in the deployment secret store:

- `Razorpay__KeyId`
- `Razorpay__KeySecret`
- `Razorpay__PlanId` (pre-created monthly ₹499 plan)
- `Razorpay__WebhookSecret`

Configure the Razorpay webhook URL as
`https://bivzy-api.onrender.com/api/hooks/billing/razorpay-webhook`. The API applies
EF Core PostgreSQL migrations on startup. Do not expose the API until the
PostgreSQL database, HTTPS, CORS origins, secret values, backups, monitoring,
and rate limiting are configured for production.

The frontend's browser replay targets loopback only and requires the local
receiver to allow CORS. Captured auth/signature headers are excluded unless
the user explicitly opts in; cookies are never replayed.
