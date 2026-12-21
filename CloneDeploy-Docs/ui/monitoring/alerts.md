# Active Alerts

Open **Monitoring > Alerts > Active Alerts** to see unresolved problems. The page refreshes every 30 seconds while open. Select **Refresh** for an immediate update. Search by device or check and filter by severity. Critical alerts appear first.

The event value is the measurement at the last alert change. A dash indicates a check without a numeric reading, such as Device offline. Start times and timeline entries use the server’s local time zone. Duration shows hours, minutes and seconds since the alert opened.

Select a check name to open the alert and its timeline.

**Outage impact** appears on active alerts when a failed parent check makes downstream devices or services unreachable. **Downstream affected** counts each visible, enabled device or service once across the blocked branches. A working redundant path keeps the child out of the count. When both redundant paths fail, both parent alerts can reference the same affected child.

**Alerts with notifications paused** counts existing open alerts on those affected devices and services. An outage can affect many devices while this number stays at zero. Select the impact count to see affected names and **Open alerts** for each. Select a name to open its [dependencies](target-dependencies.md). The counts reflect current conditions and clear when connectivity returns.

- **Acknowledge** records the signed-in administrator and stops repeat reminders. It leaves the alert open. Escalation and recovery emails still follow the [notification rules](notifications.md).
- **Suppress notifications** mutes email for this alert, including recovery. **Resume notifications** allows subsequent changes to send email again.
- Enter a **Note** and choose **Add note** to record troubleshooting steps. Notes retain the author and time.
- **Accept baseline** approves the exact snapshot shown for a file, local group or firewall change on this device. Verify the change on the device before accepting. The agent receives it at check-in and reports recovery after the configured healthy duration.
- **Refresh** reloads the timeline. **Close** dismisses the dialog.

A warning that becomes critical remains one alert. The agent reports recovery after the recovery condition holds for its configured duration. The server handles recovery for Device offline checks. A recovered alert moves out of this list. Removing the last applicable assignment or changing the check definition retires the old alert. See [Alert History](history.md) for earlier activity.

Monitoring View allows inspection. Changes also require Monitoring Edit.

[Network Devices](targets.md) can open alerts for individual checks. An unavailable probe raises one alert after 90 seconds and its dependent checks show Unknown.
