# Monitoring Profiles

Open **Monitoring > Configuration > Monitoring Profiles**. Profiles assign [checks](monitors.md) independently of deployment policies. You can also assign individual checks from [Devices > Configure Monitoring](devices.md) or [Network Devices](targets.md). Agent checks start or stop at the next successful check-in. Use Check In Now to apply a change sooner. Keep the combined assignment at or below 256 distinct agent checks per device.

For [Network Devices](targets.md), choose **Network device profile** when creating a profile. Select network checks and enable the profile. Assign it on each target. Device and group assignments apply only to managed device profiles.

Use **Duplicate Monitoring Profile** in the row’s Actions column to open a copy. Enter a new name, review the settings and select **Create**. The copy has independent checks and starts without assignments. Network profiles copy SNMP defaults only if you have permission to configure them.

## Device profiles

1. Choose **New Monitoring Profile** and enter a unique **Name** and optional **Description**.
2. Select one or more **Platforms**. The platform filter applies to both direct and group assignments. Each check must support at least one selected platform. A mixed profile can include Windows Event Log and Linux system journal checks. Each device receives only compatible checks. When names or paths vary by operating system, use separate checks and platform-specific profiles.
3. Choose **Add check** for each check. Use the edit or delete button on its row to change the profile. Changes apply to all devices using the profile. If you change platforms, remove any incompatible selections before saving.
4. Search **Device Groups** or **Devices** to assign the profile. Use the remove button on an assignment to deselect it.
5. Select **Create**. Profiles start disabled. Open a profile, select **Enabled** and choose **Save** to activate its assignments. **Cancel** discards edits.

An enabled profile needs at least one check. You can assign it later. Static groups, dynamic groups and **All Devices** are supported. Changes to group membership apply when the device configuration is next resolved. Archived and unprovisioned devices are excluded.

For a small deployment, assign a profile to a server group and leave workstations unassigned. Use **Alerts only** on checks that do not require performance history. If several profiles assign the same check to a device, its configuration contains that check once. Separate check definitions can have different thresholds for the same metric.

Disable a profile to suspend its assignments or delete it to remove them. The check definitions remain available. A device can still receive a check through another enabled profile.

Monitoring View allows inspection of profiles and assignments. Changes require both Monitoring View and Monitoring Edit. Profiles containing script checks also require Deploy actions permission.

## Network device defaults

For a fleet of switches, create a **Network device profile**, choose **Switch** as the **Device type** and add Ping if you want availability alerts. Administrators can select a managed **SNMP credential**, **SNMP template** and **SNMP port**. The template defines how to read hardware values. A device that inherits the credential starts collecting SNMP data when enabled. Add **SNMP system** to the profile to set a common polling interval and receive failure alerts. The checks set polling intervals, alert conditions and thresholds. Save and enable the profile.

Select this profile when creating each switch. Each device has its own address and monitoring source. Inherited settings follow profile changes. Clear a setting under **Use profile defaults** to keep a local override. Managed devices can use multiple profiles, while a new network device has one optional primary profile.
