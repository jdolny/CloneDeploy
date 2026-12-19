# Active Alerts

Open **Monitoring > Alerts > Active Alerts** to see unresolved problems. The page refreshes every 30 seconds while open. Select **Refresh** for an immediate update. Search by device or check and filter by severity. Critical alerts appear first.

The event value is the measurement at the last alert change. A dash indicates a check without a numeric reading, such as Device offline. The start time is in UTC. Duration shows hours, minutes and seconds since the alert opened.

Select a check name to open the alert and its timeline.

- **Acknowledge** records the signed-in administrator and stops repeat reminders. It leaves the alert open. Escalation and recovery emails still follow the [notification rules](notifications.md).
- **Suppress notifications** mutes email for this alert, including recovery. **Resume notifications** allows subsequent changes to send email again.
- Enter a **Note** and choose **Add note** to record troubleshooting steps. Notes retain the author and time.
- **Accept baseline** approves the exact snapshot shown for a file, local group or firewall change on this device. Verify the change on the device before accepting. The agent receives it at check-in and reports recovery after the configured recovery duration.
- **Refresh** reloads the timeline. **Close** dismisses the dialog.

A warning that becomes critical remains one alert. The agent reports recovery after the recovery condition holds for its configured duration. The server handles recovery for Device offline checks. A recovered alert moves out of this list. Removing the last applicable assignment or changing the check definition retires the old alert. See [Alert History](history.md) for earlier activity.

Monitoring View allows inspection. Changes also require Monitoring Edit.

[Network Targets](targets.md) can open alerts for individual checks. An unavailable probe raises one alert after 90 seconds and its dependent checks show Unknown.
