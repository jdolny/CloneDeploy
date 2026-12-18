# Network Map

Open **Monitoring > Network Map** or choose **Network Map** on [Network Targets](targets.md). The map shows the [parent checks](target-dependencies.md) configured in CloneDeploy. It does not discover physical cables, switch ports or routing tables.

## Trace a path

Parents appear on the left and their children on the right. Each device appears once. When a device has two upstream paths, both lines lead to the same card. Targets without visible connections appear under **Unlinked targets**.

Select a card to highlight its connections. The panel shows each upstream (←) and downstream (→) neighbor, the availability monitor and its current status. Choose a neighbor to inspect its connections. Select the device name in the panel or the open icon on a card to view details. Select the same card again or close the panel to clear the selection.

Search by name or address. **Issues only** includes failed, unreachable, unknown, warning and critical results. Filters keep the upstream paths to matching devices, so healthy parents can still appear. The counts summarize the visible cards. Scroll to move around a large map. Use the minus and plus buttons to zoom, or select the percentage to return to 100%.

## Read the status

- A target card uses the same check status as [Network Targets](targets.md). A failed application check can turn the card red while a successful parent ping keeps the path green.
- Each line represents its own parent check. Green means healthy and red means failed. Dashed lines indicate an unreachable, disabled or unknown path.
- A child becomes unreachable when every configured path is down. For example, if the core switch stops responding while the backup path still works, downstream checks can continue.
- **Managed devices** adds devices with a configured parent. This requires Device View in addition to Monitoring View. A managed device card shows the active alert severity or unreachable status. No active alerts does not confirm that the device is online.

The page reads stored results every 30 seconds. **Refresh** reloads those results immediately. Neither action starts a probe or changes monitor intervals.
