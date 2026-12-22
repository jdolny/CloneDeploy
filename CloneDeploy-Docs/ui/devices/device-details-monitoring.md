# Device monitoring

Open a device and select **Monitoring**. This tab requires Device View and Monitoring View.

- [Checks](device-monitoring-checks.md) lists applicable checks, profiles and assignment sources.
- [Alerts](device-monitoring-alerts.md) shows active alerts and recent history.
- [Performance](device-monitoring-performance.md) charts reported samples.
- [Dependencies](device-monitoring-dependencies.md) shows upstream devices and dependent paths.

## Configure monitoring

Choose **Configure Monitoring** with Monitoring Edit permission. Select **Monitoring Profiles** or **Add check**. Edit or remove individual checks here. To change an inherited check, open its [group](device-groups-monitoring.md) or [profile](../monitoring/profiles.md). Choose **Save** to apply changes at the next check-in or **Cancel** to discard them.

To use this agent as a source for [Network Devices](../monitoring/targets.md) or [Services](../monitoring/services.md), open **Configure Monitoring**, enable **Allow this device to act as a monitoring probe** and choose **Save**. Reassign or remove its targets before disabling this option. The switch appears only when configuring one device.
