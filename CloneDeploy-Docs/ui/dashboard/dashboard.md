# Dashboard

The Dashboard gives you a quick overview of your managed devices, recent deployment activity, and service health. Use it to spot issues and decide what to investigate next. Select a count, chart, or notice to open the relevant records. Check the refreshed timestamp when interpreting the information.

> [!IMPORTANT]
> **Needs Attention** highlights items that may require follow-up, such as pending enrollment requests, failed tasks, updates awaiting approval, or server health issues. Select a notice to investigate. The section appears only when there are notices available to you; its absence does not mean the entire environment is free of issues.

Your Dashboard reflects your permissions. Different users may see different cards, notices, counts, and task results. Some users see only their own tasks, while users with broader access can see tasks across the environment. Administrators also see server-specific notices, including available CloneDeploy and main-server .NET updates.


## Server certificates

The compact **Server certificates** panel requires Device View permission. It counts unique certificates by thumbprint across provisioned, non-archived Windows servers, using only the Local Computer Personal store (`LocalMachine\My`). Windows Server detection uses an operating-system caption containing “server”, matching Windows Update status.

**Expiring within 30 days** excludes certificates already expired. **Expired** includes certificates whose expiration time has been reached. Missing expiration dates are excluded. These counts use the dashboard snapshot time and do not change with the 7-day/30-day task-history range.

Select either row to open a searchable, paginated certificate list, ordered by earliest expiration. Each certificate appears once, even when installed on several servers. The list shows subject, friendly name, expiration, days remaining or overdue (rounded up), server count, issuer and thumbprint.

Select a certificate subject or server count to open its server list. Each server appears once, with its last inventory time. Select the server name to open its certificate inventory in a new tab. Select **Close** to dismiss either dialog.

Counts and both dialogs use the same reported-inventory snapshot. Reload the dashboard to refresh it. Certificates may no longer be used by a service; this is a review list rather than confirmation of a service failure.
