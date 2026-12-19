# Monitored devices

Open **Monitoring > Devices** to review agents with active checks. Select a device to see its [performance, alerts and effective checks](../devices/device-details-monitoring.md). Each check shows its interval and sources, including any groups that supply the check directly. The CPU, memory and disk columns show the latest reported averages from the past hour. A dash means no recent summary is available.

## Assign checks

1. Choose **Add Devices**, or select **Manage assignments** on a row to start with that device.
2. Select **Assign**. Search **Devices** or **Device Groups** and select one or more results.
3. Select **Direct checks** or search **Checks** for a custom check. You can also select **Profiles** to reuse a set of checks. Enable a profile in [Configuration](profiles.md) for its checks to take effect.
4. Choose **Assign** to apply the selections. **Cancel** discards them. Agents receive changes at the next successful check-in.

To stop monitoring, select **Remove**, choose the same devices or groups and checks or profiles, then select **Remove** again. This removes only the selected assignments. A device can still inherit the check from another profile or group.

To track lost contact, assign **Device offline** to the devices that should remain online. This check is optional.
