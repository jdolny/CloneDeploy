# Monitoring health

On the [Dashboard](../dashboard/dashboard.md), select **View all** on the **Monitoring health** card to review [managed devices](devices.md), [network devices](targets.md) and [services](services.md) with assigned checks. Each appears once. The page refreshes every 30 seconds. Select **Refresh** for an immediate update.

| Status | Meaning |
|---|---|
| Critical | A critical alert is open. |
| Warning | A warning is open or a network check failed. |
| No active alerts | No alerts are open. Check **Availability** for agent connectivity. |
| Unknown | A network target has missing or stale results. |
| Unreachable | A parent path is down. |

The **Availability** column shows connectivity separately from alert status. A device can be online with a failed service or offline with no active alerts.

Select a status to filter the lists. Select it again to clear the filter. Search by device name. With Device View permission, select a device to see its [monitoring details](../devices/device-details-monitoring.md).

The two alert lists show up to five [active alerts](alerts.md) by severity and most recent change, and the five latest recoveries. These lists cover all monitored devices regardless of the table filters. Select a check name for the alert timeline. Monitoring timestamps, chart labels and tooltips use the CloneDeploy server’s local time zone.

The **Bandwidth** table lists [monitored interfaces](target-interfaces.md) with current inbound and outbound rates and peak directional utilization. Select a port name to open [Performance > Bandwidth](target-bandwidth.md) with that interface first.

Use [Network Devices](targets.md) to inspect service status and response time history. Open a device’s [Dependencies](target-dependencies.md) to trace parent checks and downstream outages. Select the impact count on an active alert to see the affected devices and services.
