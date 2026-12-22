# Managed Devices

Open **Monitoring > Managed Devices** to review agents with active checks. Select a device to see its [performance, alerts and effective checks](../devices/device-details-monitoring.md). Performance checks show their warning and critical thresholds. Each check shows its interval and sources, including any groups that supply the check directly. The CPU, memory and disk columns show the latest reported averages from the past hour. A dash means no recent summary is available.

The [health status](overview.md) reflects open alerts and availability. For performance checks that report history, the device's **Checks** tab compares the latest reported average with the warning threshold. **No data** means no recent summary is available. Agent alerts use individual samples and the configured durations, so the alert and the average can differ. Alerts-only checks show their alert state.

## Assign checks

The Managed Devices list is read-only. To configure monitoring, choose one of these locations with Monitoring Edit permission.

- **Devices** — Select rows and choose **Configure Monitoring**. Selecting one device loads its current assignments. Selecting several adds checks and profiles to each device without replacing existing assignments.
- **Devices > [device] > Monitoring** — Choose **Configure Monitoring** to manage [one device](../devices/device-details-monitoring.md).
- **Device Groups > [group] > Monitoring** — Choose **Configure Monitoring** to manage [group assignments](../devices/device-groups-monitoring.md).

Choose **Add check** under **Checks** or select **Monitoring Profiles** to reuse a set of checks. Enable the profile in [Configuration](profiles.md) for its checks to take effect. Choose **Save** to apply the selections or **Cancel** to discard them. Agents receive changes at the next successful check-in.

When configuring one device, enable **Allow this device to act as a monitoring probe** to use it as a monitoring source. Reassign its targets before disabling this setting.

To stop monitoring, open one device or group. Remove a check with the delete button or remove a profile from the picker, then choose **Save**. Edit inherited checks on the source profile or group.

**Availability** shows **Online** when a valid agent connection or check-in was seen in the last 90 seconds. Otherwise it shows **Offline**. A failed parent path takes precedence and shows **Unreachable**. The **Status** column and alert count show alert health separately.

Assign **Device offline** to receive alerts for lost contact. The check uses its configured offline and healthy durations. While contact is lost on a device with this check, notifications for other agent checks pause. Existing alerts stay open. A device without this check can show **Offline** without generating an offline alert.
