# Dashboard

The Dashboard gives you a quick overview of your managed devices, recent deployment activity, and service health. Use it to spot issues and decide what to investigate next. Select a count, chart, or notice to open the relevant records. Check the refreshed timestamp when interpreting the information.

<div class="ui-controls-spacer"></div>

> [!IMPORTANT]
> **Needs Attention** highlights items that may require follow-up, such as pending enrollment requests, failed tasks, updates awaiting approval, or server health issues. Select a notice to investigate. This section always appears above the cards when there are notices for you. It stays visible even if you hide every card.

Your Dashboard reflects your permissions. Different users may see different cards, notices, counts, and task results. Some users see only their own tasks, while users with broader access can see tasks across the environment. Administrators also see server-specific notices, including available CloneDeploy and main-server .NET updates.


## Customize your dashboard

Select **Customize dashboard**. Check the cards to show, then drag the handle on a card to its new position or use the arrow buttons. Choose **Small**, **Medium** or **Full width**. These occupy a quarter, half or all of a row on a large screen. Cards stack on narrower screens.

Select **Save** to keep the layout for your account across browsers. **Cancel** discards edits. To restore the original layout, select **Reset to defaults** and **Save**. Needs Attention is outside the customizable layout.

## Threat intelligence cards

With Software Reports permission, add either card in the dashboard editor.

- **Threat intelligence** shows up to four open high or urgent threats from the past seven days. Select a CVE to check the evidence and affected devices.
- **Emerging threats** shows up to five unacknowledged stories with coverage in the past seven days, ranked by news signals. Select a headline to review the related articles.

Select **Review** to open the corresponding tab under **Security**.

## Monitoring cards

Users with Monitoring View can select these cards.

**Monitoring health**

Counts by alert status across managed devices, network devices and services. Select a count to see matching resources. Connectivity is separate from alert status.

**Active alerts and Recent recoveries**

Up to five alerts or recoveries. Select a check to see its timeline.

**Bandwidth**

Up to five monitored interfaces ordered by utilization. Select a port to open its bandwidth graph.

**Unreachable devices**

Devices blocked by an upstream dependency.

**Services with alerts**

Services with active warnings or critical alerts.

**Highest CPU utilization, Highest memory utilization and Highest disk usage**

The five highest latest reported averages for each metric from the past hour. These require checks with history enabled.

The optional security cards are **Security alerts**, **Changes awaiting approval**, **Recent security incidents**, **Disabled protection** and **Excessive authentication failures**. Each lists up to five incidents. Select **View all** to open a filtered alert report.

Monitoring cards refresh every 30 seconds. The rest of the dashboard refreshes every five minutes. Automatic refresh pauses while the browser tab is hidden or the layout is being edited. Select **Refresh** to update all visible cards and notices.

## Reporting periods

Deployment results and recent deployment activity use a fixed seven-day window. Other indicators retain their own time periods, such as failed tasks in the last 24 hours and certificates expiring within 30 days. There is no dashboard-wide date filter.

## Server certificates

The compact **Server certificates** panel requires Device View permission. It counts unique certificates by thumbprint across provisioned, non-archived Windows servers, using only the Local Computer Personal store (`LocalMachine\My`). Windows Server detection uses an operating-system caption containing “server”, matching Windows Update status.

**Expiring within 30 days** excludes certificates already expired. **Expired** includes certificates whose expiration time has been reached. Missing expiration dates are excluded. These counts use the dashboard snapshot time and do not change with the fixed seven-day task-history window.

Select either row to open a searchable, paginated certificate list, ordered by earliest expiration. Each certificate appears once, even when installed on several servers. The list shows subject, friendly name, expiration, days remaining or overdue (rounded up), server count, issuer and thumbprint.

Select a certificate subject or server count to open its server list. Each server appears once, with its last inventory time. Select the server name to open its certificate inventory in a new tab. Select **Close** to dismiss either dialog.

Counts and both dialogs use the same reported-inventory snapshot. Select **Refresh** to update it. Certificates may no longer be used by a service; this is a review list rather than confirmation of a service failure.

## Managed Server Health

The default layout places **Managed Server Health** first and gives it a full row. It requires Device View permission and covers provisioned, non-archived Windows agents whose OS caption contains “server”. It uses the dashboard snapshot, independently of the fixed seven-day task-history window.

Each indicator counts servers, not issues. Select one to show a searchable, paginated table beneath the indicators; select it again to collapse the table. The table includes affected and unknown servers, last reported details, last inventory time and last check-in time. Server names link to device details.

- **Low disk space:** at least one reported fixed volume with less than 10% free space. Details list drive, free GB and free percent. Volumes with no reported positive capacity are excluded.
- **Reboot required:** Windows Update inventory reports a pending reboot. This does not check every possible Windows restart condition.
- **Missing approved updates:** visible, uninstalled updates at both the approved and current revision. Requires Windows Update report permission as well as Device View. The server-specific row also remains in Windows Update status. Managed Server Health separates stale or missing update inventory as unknown, while Windows Update status counts matching reported updates regardless of inventory age.
- **Expiring certificates:** servers with Personal-store certificates expiring within 30 days, excluding expired certificates. The separate Server certificates panel retains its unique-certificate counts and certificate-to-server drill-down.
- **Overdue check-ins:** no check-in within 24 hours, including never checked in.
- **Stale inventory:** general inventory older than 7 days or missing.

Disk and certificate results are unknown when general inventory is stale or missing. Disk results are also unknown when no usable volumes were reported. Update and reboot results are unknown when their Windows Update inventory is missing, unsuccessful or older than 7 days; reboot is also unknown when the reported reboot flag is absent. Unknown servers have a separate count and appear in the detail table with their last reported values. They are not counted as currently affected or presented as healthy.

This section is inventory-based, not live monitoring or an overall health score. Select **Refresh** for a new snapshot. Certificate collection can be incomplete even when general inventory is recent; these indicators only describe reported data.
