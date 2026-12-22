# Deploy Relay with Render and Neon

Use [Neon Free](https://neon.com/pricing) for durable PostgreSQL and a [Render Free web service](https://render.com/docs/free) for the browser, API and SignalR hub. Both run independently of your PC. Render provides a public HTTPS hostname and terminates TLS. There is no VM, SSH key, registry or custom domain to manage.

## Link an existing Neon project

Run `neon login` and `neon init -y --agent codex --org-id ORG_ID --project-id PROJECT_ID` from the repository root. The CLI stores the link in `.neon` and connection details in `.env`. Both files are ignored. The checked-in `neon.ts` and npm files configure the Neon CLI only. The web application continues to build with .NET.

Use the direct `DATABASE_URL_UNPOOLED` value for the hosting provider's `NEON_DATABASE_URL` secret. The API does not automatically load the local `.env` file. This keeps normal development and integration tests separate from cloud data. Never commit connection URLs, paste them into chat or use production credentials for tests.

## First deployment

1. Sign in to [Neon](https://console.neon.tech/) and select the linked project or create a **Free** PostgreSQL project in Frankfurt. In **Connect**, turn off connection pooling and copy the direct PostgreSQL URL. Use a separate empty project so Relay can apply its schema. Existing local users and messages stay local.
2. In [Render](https://dashboard.render.com/), link the GitHub account that owns the repository. Select **New → Blueprint** and choose `Asser-ElSayed/Chat-Server` through the GitHub integration. Choose **develop** as the Blueprint branch and `render.yaml` as the path. The default branch does not contain this configuration.
3. Set `NEON_DATABASE_URL` in Render's secret prompt to the direct URL starting with `postgresql://`. Paste only the URL, without a shell command or quotes. Keep it out of chat, logs, Git and screenshots. The Blueprint generates a JWT signing key. Keep that key stable across deployments.
4. Confirm the preview lists only one **Free** web service. Do not add a payment method or select paid resources. If Render returns HTTP 402 or `need_payment_info`, the workspace is blocked even for the Free plan. Stop and contact Render support before retrying. Leave the Oracle repository variable `RELAY_IP` unset.
5. Apply the Blueprint. Open the actual `onrender.com` URL shown on the service dashboard. The first deployment runs migrations before accepting traffic. `/live` checks the running process without waking PostgreSQL. `/health` should return **Healthy** with the database connected and migrations applied.
6. Register two accounts in separate browser profiles. Create a room, invite the second user, refresh their room list, and exchange messages. Disconnect and reconnect the second browser to verify recovery.

## Continuous deployment

GitHub Actions builds and tests the solution and checks a Linux image with a disposable PostgreSQL database. The managed-host check exercises startup migrations, the public WebSocket hostname and health endpoints. [Render checks the CI results](https://render.com/docs/deploys) on the linked develop branch, then builds its own image from that commit. For changes to the Blueprint itself, review the infrastructure sync separately. Keep the Blueprint and service branches set to develop. Production credentials belong only on Render.

The Docker image listens on port 8080. `RENDER_EXTERNAL_HOSTNAME` supplies the public host for the WebSocket policy. For a custom domain, set `PublicHost` to the exact domain without a scheme. `MigrateOnStartup=true` is intended for one instance. Keep migrations backward-compatible. Reverting an app version does not revert the schema. Back up important data before schema changes.

## Free-plan behavior

- Render sleeps after 15 minutes without inbound traffic. Opening the site again can take about a minute. Leave sleep enabled. The service has no persistent filesystem.
- Neon can suspend idle database compute. Its storage survives app restarts, subject to free-plan limits. Review usage in both dashboards. Export backups separately for important data.
- This setup suits a portfolio or small test group. It does not guarantee uninterrupted service. Use access and abuse controls before opening registration to a large audience.
