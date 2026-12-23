# ARTISTO hosted monitoring

Prometheus, Blackbox Exporter and Grafana run locally in Docker Desktop. They monitor
https://artisto-gxta.onrender.com, not a local app or database. Collection and alert
evaluation stop when Docker stops.

## One-time setup

1. Deploy the version that protects `/metrics` **before** enabling monitoring on Render.
   Older versions expose metrics publicly when enabled.
2. From the repository root, generate a random token in PowerShell. This writes a
   Git-ignored file and copies the token to your clipboard without printing it.
   If a token already exists, use the existing value instead of regenerating it.

   ```powershell
   $bytes = New-Object byte[] 32
   $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
   $rng.GetBytes($bytes)
   $rng.Dispose()
   $token = [BitConverter]::ToString($bytes).Replace('-', '')
   Set-Content -Path monitoring/metrics.token -Value $token -Encoding ascii -NoNewline
   Set-Clipboard -Value $token
   ```

3. In the Render service's Environment settings, paste the token as `Monitoring__Token`
   and set `Monitoring__Enabled` to `true`. Save both together and redeploy. Keep the
   token private. On another machine, put the same token alone in `monitoring/metrics.token`
   (plain text, no quotes or `Bearer` prefix). Only Prometheus mounts this secret.

## Run and verify

If the previous local demo stack is still running, stop it with its original Compose
file first. Run from the repository root:

```powershell
docker compose -f docker-compose.monitoring.yml up -d
```

- Open http://localhost:9090/targets. All three jobs should be UP. In Prometheus,
  check that `probe_success` is 1 for both health probes; UP alone only confirms the
  exporter answered. The liveness alert fires after one minute of failed or missing probes.
- The public `/health/live` and `/health` endpoints do not require a token. An anonymous
  request to `/metrics` should return 401 when configured. A 404 means monitoring is
  disabled or the server token is missing. If the metrics job returns 401, check that
  both tokens match. Recreate Prometheus after changing the local token file.
- Open http://localhost:3000 and select **ARTISTO Monitoring**. The first-login
  credentials are `admin` / `admin`; change the password when prompted.
- Browse the hosted marketplace and watch requests/min change after a few 15-second
  scrapes. Orders placed on Render change the real hosted database; use test listings
  and accounts only.

## Custom order metrics

| Prometheus metric | Recorded when |
| --- | --- |
| `artisto_orders_placed_total` | A direct purchase or accepted offer commits its order transaction. |
| `artisto_orders_completed_total` | The buyer confirms receipt and the completed order is successfully saved. |

Both counters start at zero each time the hosted application process starts. They
measure successful events, not historical database totals. Failed requests, rolled-back
transactions and repeated completion attempts do not increase them.

Stop the monitoring stack without removing its data:

```powershell
docker compose -f docker-compose.monitoring.yml down
```
