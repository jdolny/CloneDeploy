# Dashboard

The Dashboard gives you a quick overview of your managed devices, recent deployment activity, and service health. Use it to spot issues and decide what to investigate next. Select a count, chart, or notice to open the relevant records. Check the refreshed timestamp when interpreting the information.

> [!IMPORTANT]
> **Needs Attention** highlights items that may require follow-up, such as pending enrollment requests, failed tasks, updates awaiting approval, or server health issues. Select a notice to investigate. The section appears only when there are notices available to you; its absence does not mean the entire environment is free of issues.

Your Dashboard reflects your permissions. Different users may see different cards, notices, counts, and task results. Some users see only their own tasks, while users with broader access can see tasks across the environment. Administrators also see server-specific notices, including available CloneDeploy and main-server .NET updates.


Deployment results and recent deployment activity use a fixed seven-day window. Other indicators retain their own time periods, such as failed tasks in the last 24 hours and certificates expiring within 30 days. There is no dashboard-wide date filter.

## Server certificates

The compact **Server certificates** panel requires Device View permission. It counts unique certificates by thumbprint across provisioned, non-archived Windows servers, using only the Local Computer Personal store (`LocalMachine\My`). Windows Server detection uses an operating-system caption containing “server”, matching Windows Update status.

**Expiring within 30 days** excludes certificates already expired. **Expired** includes certificates whose expiration time has been reached. Missing expiration dates are excluded. These counts use the dashboard snapshot time and do not change with the fixed seven-day task-history window.

Select either row to open a searchable, paginated certificate list, ordered by earliest expiration. Each certificate appears once, even when installed on several servers. The list shows subject, friendly name, expiration, days remaining or overdue (rounded up), server count, issuer and thumbprint.

Select a certificate subject or server count to open its server list. Each server appears once, with its last inventory time. Select the server name to open its certificate inventory in a new tab. Select **Close** to dismiss either dialog.

Counts and both dialogs use the same reported-inventory snapshot. Reload the dashboard to refresh it. Certificates may no longer be used by a service; this is a review list rather than confirmation of a service failure.

## Managed Server Health

The full-width Managed Server Health card appears immediately after Needs attention, before Windows Update status. It requires Device View permission and covers provisioned, non-archived Windows agents whose OS caption contains “server”. It uses the dashboard snapshot, independently of the fixed seven-day task-history window.

Each indicator counts servers, not issues. Select one to show a searchable, paginated table beneath the indicators; select it again to collapse the table. The table includes affected and unknown servers, last reported details, last inventory time and last check-in time. Server names link to device details.

- **Low disk space:** at least one reported fixed volume with less than 10% free space. Details list drive, free GB and free percent. Volumes with no reported positive capacity are excluded.
- **Reboot required:** Windows Update inventory reports a pending reboot. This does not check every possible Windows restart condition.
- **Missing approved updates:** visible, uninstalled updates at both the approved and current revision. Requires Windows Update report permission as well as Device View. The server-specific row also remains in Windows Update status. Managed Server Health separates stale or missing update inventory as unknown, while Windows Update status counts matching reported updates regardless of inventory age.
- **Expiring certificates:** servers with Personal-store certificates expiring within 30 days, excluding expired certificates. The separate Server certificates panel retains its unique-certificate counts and certificate-to-server drill-down.
- **Overdue check-ins:** no check-in within 24 hours, including never checked in.
- **Stale inventory:** general inventory older than 7 days or missing.

Disk and certificate results are unknown when general inventory is stale or missing. Disk results are also unknown when no usable volumes were reported. Update and reboot results are unknown when their Windows Update inventory is missing, unsuccessful or older than 7 days; reboot is also unknown when the reported reboot flag is absent. Unknown servers have a separate count and appear in the detail table with their last reported values. They are not counted as currently affected or presented as healthy.

This section is inventory-based, not live monitoring or an overall health score. Reload the dashboard for a new snapshot. Certificate collection can be incomplete even when general inventory is recent; these indicators only describe reported data.
