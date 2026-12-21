# Managed Devices

Open **Monitoring > Managed Devices** to review agents with active checks. Select a device to see its [performance, alerts and effective checks](../devices/device-details-monitoring.md). Performance checks show their warning and critical thresholds. Each check shows its interval and sources, including any groups that supply the check directly. The CPU, memory and disk columns show the latest reported averages from the past hour. A dash means no recent summary is available.

## Assign checks

1. Choose **Add Devices**, or select **Manage assignments** on a row to start with that device.
2. Search **Devices** or **Device Groups**. Select one to edit current assignments. Select several to add checks or profiles in bulk. Finish selecting targets before editing checks.
3. Choose **Add check** to configure an agent check, or select **Monitoring Profiles** to reuse a set of checks. Enable the profile in [Configuration](profiles.md) for its checks to take effect.
4. Choose **Save** to apply the selections. **Cancel** discards them. Agents receive changes at the next successful check-in.

To stop monitoring, open one device or group. Remove a check with the delete button or remove a profile from the picker, then choose **Save**. Edit inherited checks on the source profile or group.

**Availability** shows **Online** when a valid agent connection or check-in was seen in the last 90 seconds. Otherwise it shows **Offline**. A failed parent path takes precedence and shows **Unreachable**. The **Status** column and alert count show alert health separately.

Assign **Device offline** to receive alerts for lost contact. The check uses its configured offline and healthy durations. While contact is lost on a device with this check, notifications for other agent checks pause. Existing alerts stay open. A device without this check can show **Offline** without generating an offline alert.
