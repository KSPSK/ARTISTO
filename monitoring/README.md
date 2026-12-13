# ARTISTO monitoring

Start the local monitoring stack from the repository root with Docker Desktop running:

```powershell
docker compose -f docker-compose.monitoring.yml up -d --build
```

Open the application at http://localhost:10000, Prometheus at http://localhost:9090 and Grafana at http://localhost:3000. The ARTISTO Monitoring dashboard is provisioned automatically. Grafana's first-login credentials are `admin` / `admin`; change the password when prompted.

## Custom order metrics

| Prometheus metric | Recorded when |
| --- | --- |
| `artisto_orders_placed_total` | A direct purchase or accepted offer commits its order transaction. |
| `artisto_orders_completed_total` | The buyer confirms receipt and the completed order is successfully saved. |

Both counters start at zero each time the application process starts. They measure successful events during the application's lifetime, not historical database totals. Failed requests, rolled-back transactions and repeated completion attempts do not increase them. No user or order identifiers are exported.

To demonstrate them live, register a seller and buyer, publish a listing with local pickup, place an order, confirm handover as the seller and confirm receipt as the buyer. Watch the Orders placed and Orders completed panels in Grafana update after the next 15-second scrape. You can also inspect the raw counters at http://localhost:10000/metrics.

Stop the stack without removing its data:

```powershell
docker compose -f docker-compose.monitoring.yml down
```
