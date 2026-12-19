# Device monitoring

Open a device and select **Monitoring**. This tab requires Device View and Monitoring View. It shows the device's applicable profiles, effective checks and their assignment sources, open alerts and up to ten alerts closed during the selected period. Select a check name to inspect the alert timeline.

## Read a performance chart

Choose **1h**, **6h**, **24h**, **7d** or **30d**. Select **Refresh** to include new reports. The vertical scale runs from 0 to 100 percent. Times are in UTC.

The line shows the average weighted by the number of samples in each report. The shaded area spans the minimum and maximum. Hover over a point to see its values. A short spike can raise the top of the shaded area while the average stays low.

Charts use summaries from [performance checks](../monitoring/monitors.md) configured for history. Alerts alone do not supply chart points. Gaps indicate missing reports. Changing a check definition starts a new series. Removing an assignment can leave earlier summaries visible until they expire.

For a current reading without a profile, open [Connect > Performance](device-connect-performance.md).

Use [Dependencies](../monitoring/target-dependencies.md) to assign upstream network targets.

Enable **Allow this device to act as a monitoring probe** to make the device available as a source for [Network Targets](../monitoring/targets.md). Reassign or remove its targets before disabling this option.
