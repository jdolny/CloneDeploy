# Monitoring health

On the [Dashboard](../dashboard/dashboard.md), select **View all** on the **Monitoring health** card to review [managed devices](devices.md), [network devices](targets.md) and [services](services.md) with assigned checks. Each appears once. The page refreshes every 30 seconds. Select **Refresh** for an immediate update.

| Status | Meaning |
|---|---|
| Critical | A critical alert is open. |
| Warning | A warning alert is open and no critical alert is open. |
| Healthy | Results are current and no alerts are open. |
| Offline | The network device failed its designated availability check or the managed device has an open offline alert. |
| Unknown | A result is missing or stale, or an agent has no recent contact and no open alert. |
| Unreachable | All configured parent paths are down. |

The **Availability** column shows connectivity separately from alert status. An agent can lose connectivity before its offline alert opens. Without an offline check, a disconnected agent does not generate an offline alert.

A threshold crossing changes the individual result immediately. **Warning** and **Critical** follow the alert and recovery durations. An acknowledged alert still counts until it closes. **Unreachable** and **Offline** take priority over alert severity. Disabled targets show **Disabled** in their lists and are excluded from health counts.

Select a status to filter the lists. Select it again to clear the filter. Search by device name. With Device View permission, select a device to see its [monitoring details](../devices/device-details-monitoring.md).

The two alert lists show up to five [active alerts](alerts.md) by severity and most recent change, and the five latest recoveries. These lists cover all monitored devices regardless of the table filters. Select a check name for the alert timeline. Monitoring timestamps, chart labels and tooltips use the CloneDeploy server’s local time zone.

The **Bandwidth** table lists [monitored interfaces](target-interfaces.md) with current inbound and outbound rates and peak directional utilization. Select a port name to open [Performance > Bandwidth](target-bandwidth.md) with that interface first.

Use [Network Devices](targets.md) to inspect service status and response time history. Open a device’s [Dependencies](target-dependencies.md) to trace parent checks and downstream outages. Select the impact count on an active alert to see the affected devices and services.
