# Bivzy API

The invoice API is currently a local development prototype. It stores invoices
and line items in `App_Data/bivzy.db` using SQLite and applies database
migrations when the app starts.

Run the API from this directory:

```powershell
dotnet run
```

The development profile listens at `http://localhost:5009`. OpenAPI is available
at `/openapi/v1.json`, and `Bivzy.Api.http` contains example requests for the
invoice endpoints.

## Before deployment

Invoice endpoints do not yet have authentication or per-user data isolation.
Do not expose this API publicly or connect it to production customer data until
authentication, authorization, ownership checks, secure secret management,
backups, and production CORS configuration are implemented.
