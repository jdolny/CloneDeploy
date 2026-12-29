# Threat intelligence

Open **Security > Threat intelligence** with Software Reports permission. Add **Threat intelligence** in the dashboard editor for the top four open urgent or high priority items from the last seven days. Select a CVE to review the evidence and open linked device records with Device View permission.

## Getting started

**Tasks > Task Scheduler > Update threat intelligence** is enabled hourly by default. Use **Run Now** for the initial import. Disabling it pauses automatic refreshes and threat email delivery. The **vulnerability evaluation** runs independently. A threat update reads saved assessments and does not request new inventory. The server downloads public feeds over HTTPS and keeps watchlists, acknowledgements and inventory local.

Use **Threat advisories** to review priority, filter activity and acknowledge CVEs. Use **Watchlist** to follow vendors or products and review suggestions from monitored devices.

## Notifications

Administrators can opt in under email notification options. Enable daily or weekly delivery and select **Threat intelligence in daily and weekly digests** for high and urgent activity. Enable **Email new urgent threats** independently to receive a grouped alert after a refresh when new urgent items appear. The initial import establishes a silent alert baseline. Alerts use the existing email delivery task and require configured SMTP. No urgent notification is sent just because a product was suggested by network monitoring.
