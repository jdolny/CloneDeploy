# Maintenance Windows

Use **Monitoring > Maintenance** to suppress email during planned work. Checks continue, and the server keeps collecting summaries and recording alerts.

1. Select **New Maintenance Window** and enter a unique **Name**.
2. Set the **Start date (server local)** and **Start time (server local)**. These fields use the CloneDeploy server’s time zone. Choose a time outside any skipped or repeated hour when the clocks change. Daily and weekly windows repeat every 24 or 168 hours, so their local start time can shift by an hour at daylight saving transitions.
3. Enter the **Duration (minutes)**. Choose **Once**, **Daily** or **Weekly** for **Recurrence**. A recurring window cannot last longer than its recurrence interval. A one-time window can last up to 365 days.
4. Select **Devices**, **Device Groups** or **Monitoring Profiles**. Any matching target suppresses notifications. A profile covers its assigned checks. Select a **Direct** entry for all direct assignments of that check. A device or group covers all its checks.
5. Turn on **Enabled** and choose **Create**. Select an existing window to edit it and choose **Save**. **Cancel** discards edits.

If windows overlap, suppression continues until the last matching window ends. When a problem is still active, rules configured for new alerts can notify recipients. An issue that opens and clears during maintenance stays in [Alert History](history.md) without generating email. Manual notification suppression takes precedence.
