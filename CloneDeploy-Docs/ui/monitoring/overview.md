# Monitoring overview

Open **Monitoring > Overview** to review devices with an enabled performance, availability, security, file, script or log check. Each device counts once, even when several [monitoring profiles](profiles.md) include it. The overview refreshes every 30 seconds. Select **Refresh** to update it immediately.

| Status | Meaning |
|---|---|
| Critical | At least one critical alert is open. |
| Warning | At least one warning is open and no critical alert is open. |
| No active alerts | No assigned check has an open alert. The device may be disconnected. |

To track lost contact, create a [Device offline monitor](monitors.md#device-offline) under **Availability** and add it to an enabled profile for the devices you want to check. The device table shows **Device offline** alongside the severity while that alert is open. The monitor controls the offline and recovery delays.

A device with only performance checks keeps its last alert state when it disconnects. Devices without an applicable performance or Device offline check are excluded.

Select a status to filter the device table. Select it again to clear the filter. Search by device name. With Device View permission, select a device to see its [monitoring details](../devices/device-details-monitoring.md).

The two alert lists show up to five [active alerts](alerts.md) by severity and most recent change, and the five latest recoveries. These lists cover all monitored devices regardless of the table filters. Select a monitor name for the alert timeline. Times are in UTC.

The **Bandwidth** table lists [monitored interfaces](target-interfaces.md) with current inbound and outbound rates and peak directional utilization. Select a port name to open its chart.

Use [Network Targets](targets.md) to inspect service status and response time history. Open [Network Map](network-map.md) to trace parent checks and downstream outages.
