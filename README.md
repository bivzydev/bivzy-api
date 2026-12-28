# bivzy-api

## Production configuration

- Set `ConnectionStrings__Hooks` to a PostgreSQL database.
- Set `ConnectionStrings__Invoices` to a persistent SQLite file path outside ephemeral container storage, or mount `/app/App_Data` as a persistent volume.
- Set all Razorpay values through the secret store: `Razorpay__KeyId`, `Razorpay__KeySecret`, `Razorpay__PlanId`, and `Razorpay__WebhookSecret`.
- Configure a persistent backup and restore procedure for `/app/App_Data/bivzy.db`.
- Review and test database migrations before deployment. Back up both databases immediately before running migrations.
- The `/health/live` endpoint checks process liveness and `/health/ready` checks database readiness.

