# Active Alerts

Open **Monitoring > Alerts > Active Alerts** to see unresolved problems. The page refreshes every 30 seconds while open. Select **Refresh** for an immediate update. Search by device or check and filter by severity. Critical alerts appear first.

The event value is the measurement at the last alert change. A dash indicates a check without a numeric reading, such as Device offline. Start times and timeline entries use the server’s local time zone. Duration shows hours, minutes and seconds since the alert opened.

Select a check name to open the alert and its timeline.

**Flapping** indicates that this check has repeatedly opened and recovered. The server continues recording changes but pauses normal notifications until the check stabilizes. Review the timeline for flapping, stabilization and skipped emails. Configure the thresholds under [Notification Rules](notifications.md).

**Outage impact** appears on active alerts when a failed parent check makes downstream devices or services unreachable. **Downstream affected** counts each visible, enabled device or service once across the blocked branches. A working redundant path keeps the child out of the count. When both redundant paths fail, both parent alerts can reference the same affected child.

**Alerts with notifications paused** counts existing open alerts on those affected devices and services. An outage can affect many devices while this number stays at zero. Select the impact count to see affected names and **Open alerts** for each. Select a name to open its [dependencies](target-dependencies.md). The counts reflect current conditions and clear when connectivity returns.

- **Acknowledge** records the signed-in administrator and stops repeat reminders. It leaves the alert open. Escalation and recovery emails still follow the [notification rules](notifications.md).
- **Suppress notifications** mutes email for this alert, including recovery. **Resume notifications** allows subsequent changes to send email again.
- Enter a **Note** and choose **Add note** to record troubleshooting steps. Notes retain the author and time.
- **Accept changes** approves the exact snapshot for this device and check. **Awaiting approval** remains visible after acknowledgement. **Accepted** means the server recorded the approval and the agent still needs to confirm recovery. Verify the change on the device before accepting. The agent receives it at check-in and reports recovery after the configured healthy duration.
- **Refresh** reloads the timeline. **Close** dismisses the dialog.

A warning that becomes critical remains one alert. The agent reports recovery after the recovery condition holds for its configured duration. The server handles recovery for Device offline checks. A recovered alert moves out of this list. Removing the last applicable assignment or changing the check definition retires the old alert. See [Alert History](history.md) for earlier activity.

Monitoring View allows inspection. Changes also require Monitoring Edit.

[Network Devices](targets.md) can open alerts for individual checks. An unavailable probe raises one alert after 90 seconds and its dependent checks show Unknown.

## Script remediation

Only managed devices with an agent can run remediation. Monitoring View, Monitoring Edit, Device View and permission to deploy actions to devices are required. Use an ordinary deployment script action compatible with the device. Condition, monitoring and inventory scripts are excluded.

1. Open the device's **Monitoring > Checks** tab and select **Remediation** on a check, or open an active alert and choose **Remediation**.
2. Choose a **Remediation script** and select **Save**. The selection applies to this check on this device, including when a profile supplies the check. Clear the selection and save to remove it. **Cancel** closes the dialog without saving further edits.
3. For manual remediation, open the alert and select **Run now**. Check the alert timeline for the deployment ID and review execution under **Tasks > Deployments**. Queuing a script does not acknowledge an alert, approve a change or confirm recovery.

**Run automatically when a new alert opens** is off by default. Enable it only after reviewing the script and target. Saving this option during an incident applies to future openings. Reminders and severity increases do not repeat the run. A recovery followed by a new incident can trigger another run.

The server checks the saved script content, check revision, device identity and approving user's access before automatic deployment. It skips stale openings over 15 minutes old, maintenance, blocked dependencies, closed incidents and duplicate pending tasks. A changed script or check needs review and a new save. The deployment can wait up to one day for a disconnected device. Review pending deployments if an alert recovers before an agent receives the script. No log text is passed to a script.

## Security reporting

Use the **Security** filter in Alerts or Alert History to narrow the report to security incidents, pending approvals, disabled protection or excessive authentication failures. Open a check to review its timeline. Security reports include alert transitions, not every matching log line.
