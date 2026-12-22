# Relay cloud deployment

The target is one Ubuntu ARM64 VM in Oracle Cloud. The local Windows PC can be shut down once the VM is live. Caddy terminates HTTPS and forwards WebSockets. PostgreSQL and the application share a private Compose network. Only SSH, HTTP and HTTPS are allowed inbound. The database starts empty. Local development users and messages are never copied automatically.

## 1. Prepare a free account and infrastructure

1. Complete [Oracle signup](https://signup.cloud.oracle.com/). Stay on the free account. Check [Always Free capacity and usage](https://docs.oracle.com/en-us/iaas/Content/FreeTier/freetier_topic-Always_Free_Resources.htm) in the home region. The stack requests one A1 Flex VM with 2 OCPUs, 12 GB RAM and a 50 GB boot volume. Check existing tenancy usage and the plan before applying. If you cannot get free capacity, wait or try another availability domain in the home region. Do not substitute paid shapes.
2. On Windows, run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File deploy/prepare-oci.ps1` from the repository root. It reuses or creates two dedicated Ed25519 keys in your Windows account's `.ssh` directory. These are unencrypted private key files. Protect the Windows account and keep an encrypted backup. Never upload a private key to OCI, Git or chat.
3. In OCI Resource Manager choose **Stacks → Create stack → My configuration → Zip file**, upload `.work/relay-oci.zip`, select a compatible Terraform version (1.5 or later), and choose the home region and compartment. Keep the generated public-key defaults. Review the plan, then apply only if the requested resources fit the free quotas. A plan alone does not launch the server.
4. Record the `RELAY_IP` and `website` outputs. Check the instance console's boot log for the SSH ED25519 fingerprint. Verify it against the first SSH prompt before accepting. From PowerShell run

```powershell
ssh -i "$HOME/.ssh/relay-oci-admin" ubuntu@PUBLIC_IP "cloud-init status --wait && docker compose version && cat /etc/ssh/ssh_host_ed25519_key.pub"
```

Wait for cloud-init to finish. Keep the server public key line for GitHub. The VM's relay account has Docker access, effectively administrator privileges. The deployment key is restricted to noninteractive commands without forwarding. Restrict who may change workflows and push to develop.

## 2. Connect GitHub Actions

Create a GitHub environment named **production** in the repository settings. Limit deployment branches to **develop**. Add these environment secrets using GitHub's encrypted secret fields.

| Secret | Value |
| --- | --- |
| `RELAY_HOST_KEY` | Verified server public key line beginning with `ssh-ed25519`, without an IP prefix |
| `RELAY_SSH_KEY` | Entire contents of the dedicated `.ssh/relay-oci-deploy` private key, including both boundary lines. Keep the admin key offline. |

Set **Settings → Secrets and variables → Actions → Variables** repository variable `RELAY_IP` to the VM's public IPv4 address, without a scheme or port. Set it last. The deploy job is skipped while it is unset. A variable scoped only to the environment cannot enable the job.

Push a reviewed change to `develop` or rerun all jobs on its most recent push. The default branch may lack this workflow, so a manual dispatch button may be unavailable. A new push is the most reliable first trigger.

## 3. Check the release

- The CI job must pass before a native ARM64 runner builds the image. The runner applies migrations on a disposable PostgreSQL instance, verifies a backup archive and checks TLS via a local Caddy proxy.
- Only a current develop build can deploy. The runner transfers the verified image and Compose files over SSH with host key checking. It needs neither OCI credentials nor a public container registry.
- The first release creates DB and JWT credentials on the host in `/home/relay/relay/secrets.env`. Back these up securely. The release script checks a pre-migration database dump, applies migrations, starts the app and proxy, and checks HTTPS. GitHub independently checks the public health endpoint.
- Open the environment URL, then `/health` and expect `Healthy`. The [sslip.io](https://sslip.io/) hostname follows `relay-A-B-C-D.sslip.io` for IP A.B.C.D. Certificate issuance depends on DNS and public reachability on ports 80 and 443. If the IP changes, update the repository variable and verify the host key again.
- Test registration, invitations, messaging and reconnect from a separate network. The free hostname is shared infrastructure. Use a domain you control before relying on this service for sensitive communication.

## Operations and limits

- This is a single host. Deployments can briefly interrupt service. Compose restarts services after reboot. Free idle instances can be reclaimed. There is no uptime guarantee.
- Pre-release dumps in `~/relay/backups` are kept for seven days on the VM. They do not protect against losing the host. Arrange independent encrypted off-host backups and test restore before storing important conversations.
- If local HTTPS readiness fails after an update, the release script tries the previous app and proxy configuration. Migrations remain applied. Use backward-compatible schema changes. A first deployment has no previous release. If a public probe fails, check DNS, security rules and certificate logs.
- To inspect status as the relay user, run `cd ~/relay && docker compose --env-file secrets.env --env-file current/release.env -f current/compose.yaml ps`. Use `logs --tail 80 app proxy` in place of `ps` for diagnostics. Never share secrets, raw configuration or tokens.
- To stop automatic deployments, remove the repository variable. The existing server continues running. Keep the stack and boot volume intact to retain data.
- The public app permits registration. Add registration controls, abuse protection and monitoring before broad public use.
