# Monitoring Profiles

Open **Monitoring > Monitoring Profiles**. Profiles assign [monitors](monitors.md) independently of deployment policies. Devices without matching enabled profiles have no background monitoring configuration. Agent checks start or stop at the next successful check-in. Use Check In Now to apply a change sooner. Keep the combined assignment at or below 256 distinct agent checks per device.

For [Network Targets](targets.md), choose **Network monitoring profile** when creating a profile. Select network monitors and enable the profile. Assign it on each target. Device and group assignments apply only to device profiles.

## Device profiles

1. Choose **New Monitoring Profile** and enter a unique **Name** and optional **Description**.
2. Select one or more **Platforms**. The platform filter applies to both direct and group assignments. Each check must support at least one selected platform. A mixed profile can include Windows Event Log and Linux system journal monitors. Each device receives only compatible checks. When names or paths vary by operating system, use separate monitors and platform-specific profiles.
3. Search **Monitors** and select each check to include. The picker filters results by the selected platforms. If you change platforms, remove any incompatible selections before saving.
4. Search **Device Groups** or **Devices** to assign the profile. Use the remove button on an assignment to deselect it.
5. Select **Create**. Profiles start disabled. Open a profile, select **Enabled** and choose **Save** to activate its assignments. **Cancel** discards edits.

An enabled device profile requires at least one monitor and one device or group. Static groups, dynamic groups and **All Devices** are supported. Changes to group membership apply when the device configuration is next resolved. Archived and unprovisioned devices are excluded.

For a small deployment, assign a profile to a server group and leave workstations unassigned. Use **Alerts only** on checks that do not require performance history. If several profiles assign the same monitor to a device, its configuration contains that monitor once. Separate monitor definitions can have different thresholds for the same metric.

Disable a profile to suspend its assignments or delete it to remove them. The monitor definitions remain available. A device can still receive a monitor through another enabled profile.

Monitoring View allows inspection of profiles and assignments. Changes require both Monitoring View and Monitoring Edit. Profiles containing script checks also require Deploy actions permission.
