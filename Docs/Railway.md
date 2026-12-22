# Relay on Railway and Neon

[Open Relay](https://relay-production-872853da.up.railway.app/) · [Database health](https://relay-production-872853da.up.railway.app/health) · [Railway project](https://railway.com/project/98adb0aa-e786-4b8e-9408-0c134c185ef0)

Railway runs the Dockerfile on a single Amsterdam replica and terminates HTTPS. Neon stores PostgreSQL data in Frankfurt. No local computer, SSH connection, Oracle instance or Render service is needed.

## Releases

1. Merge a reviewed feature into `develop`. GitHub Actions tests the solution and checks a disposable Docker deployment.
2. The Railway service source tracks `Asser-ElSayed/Chat-Server` on `develop` with Wait for CI requested. Inspect the deployment commit in Railway to confirm it matches the tested commit.
3. The server applies pending database migrations and listens on port 8080. Railway checks `/health` before sending traffic. Use backward-compatible migrations because reverting code does not revert the database.
4. Check the site and the health URL. If the release fails, inspect Railway build and deployment logs, correct the cause, or redeploy a known good version.

## Infrastructure

The configuration in [railway.ts](../.railway/railway.ts) is applied separately from code releases. Install dependencies with `npm ci`, authenticate with `railway login`, then link to the relay-chat project and its production environment with `railway link`. Run `railway config plan` before `railway config apply`. Keep variables unmanaged in the configuration.

| Railway service variable | Purpose |
| --- | --- |
| `NEON_DATABASE_URL` | Direct unpooled URI from Neon, with a TLS-verified connection |
| `Jwt__SigningKey` | Stable, independently generated signing secret. Rotation invalidates sessions. |
| `PublicHost` | Exact public hostname without the scheme for the WebSocket policy |
| `PORT` | 8080, also the generated domain target |
| `MigrateOnStartup` | true for this single instance |

Never put credentials into Git. Keep `.env` and `.neon` local. For a new deployment, choose a generated Railway domain on port 8080, update `PublicHost` to match and use the corresponding database URI. See [Neon linking instructions](Render.md#link-an-existing-neon-project).

## Staying within free usage

- Check [Railway usage](https://railway.com/account/usage) and [the current free and trial terms](https://docs.railway.com/reference/pricing/free-trial). New accounts can start on a trial. If it ends, select the no-card Free plan and redeploy if required. Exhausting the monthly allowance can stop the service.
- Idle sleep is enabled. The first visit after inactivity can be slower. Avoid keep-alive requests that consume free usage.
- Review [Neon Free limits](https://neon.com/pricing) and keep independent database backups for data that matters. Neither free tier guarantees uninterrupted availability.
- Public registration is enabled. Restrict registration and add abuse controls before sharing widely.
