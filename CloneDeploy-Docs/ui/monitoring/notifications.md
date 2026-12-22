# Notification Rules

Open **Monitoring > Configuration > Notification Rules**. Configure [server email](../administration/email-notifications.md) and verify it using Send Test Email before enabling monitoring notifications.

1. Select **New Notification Rule**, enter a unique **Name** and turn on **Enabled** when ready.
2. Select **Warning**, **Critical** or both. Under **Notify on**, select **New alert**, **Warning becomes critical** or **Recovery**. Select **Critical** to receive notifications when an open warning becomes critical. Recovery uses the severity of the alert being cleared.
3. Set **Repeat every (minutes)** to zero to disable reminders. A positive interval repeats a notification until acknowledgment or recovery. An escalation replaces the earlier reminder schedule.
4. Select **Recipient groups** to email direct members of application user groups with valid addresses, or enter **Email addresses** separated by commas, semicolons or new lines. You can use both. A recipient matching more than once receives one message per event. The first matching rule determines that address's reminder interval.
5. Choose **Scope**. Use **All monitored resources**, **All managed devices**, **All network devices** or **All services** to include both current and future resources in that category. **Selected resources** is the default.
6. For **Selected resources**, search **Managed Devices**, **Device Groups**, **Network Devices**, **Services** or **Monitoring Profiles**. Select at least one entry. A match in any selector is enough.
7. Choose **Create**. Select the rule name to edit it and choose **Save**. **Cancel** discards changes. New and edited rules apply to subsequent events. Disable a rule to stop future mail.

## How scope works

A device or service selection includes all its current and future checks. Network device selections include interface alerts. A group follows its current membership, including dynamic groups. The server checks membership again before sending. Probe availability alerts belong to the managed device running the probe.

A monitoring profile covers the checks supplied through that profile. Existing **Direct** entries still cover direct assignments of the specified check. To cover the entire resource, select its name in the appropriate resource picker and remove the direct entry. Selecting a broader category replaces individual selections when you save.

[Maintenance Windows](maintenance.md) suppress messages while monitoring continues. A persistent problem can trigger a new alert notification when maintenance ends. Acknowledging an alert stops reminders. Suppressing it also stops other email about that alert.

If the server email relay rejects a message, CloneDeploy retries after five minutes and again ten minutes after the second rejection. Uncertain delivery is recorded without another attempt. Check [Alert History](history.md) for results.

## Related maintenance settings

Alert emails show the start and event times in the server’s local time zone with the numeric offset.

For scheduled changes, use a maintenance window with a **Start date (server local)**, **Start time (server local)**, **Duration (minutes)** and **Recurrence**. Use the same **Scope** options as notification rules. Monitoring View and Monitoring Edit are required to manage both rules and windows.
