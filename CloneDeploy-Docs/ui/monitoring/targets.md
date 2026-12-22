# Network Devices

Open **Monitoring > Network Devices** to monitor switches, printers, routers and other infrastructure. For a standalone ping or website check, use [Services](services.md).

Select a health status above the list to filter it. Select the same status again to clear the filter. You can combine a status with a search. The count beside the search shows matches out of the total, and **Last updated** shows when the list refreshed.

Select a device name to open its **Overview**. Use the tabs on the left to review [Checks](target-checks.md), **Interfaces** for SNMP devices, **Performance**, **Alerts** and **Dependencies**. The back arrow returns to the list. Select **Refresh** from the upper-right menu or use the **Refresh** button with view-only access.

To reuse settings, choose **Duplicate Network Device** in the list or the menu beside **Edit**. Enter a new name and address. The draft retains profiles, probe and SNMP settings. Direct checks are independent copies. Configure dependencies and port watches separately. Duplicating a device with SNMP credentials requires administrator access.

## Set up a device

1. Select **New Network Device**. Enter a **Name**, optional **Description** and one **IP address or hostname** without a scheme, port or path.
2. Choose the **Monitoring source**. The server is the default. To use a remote probe, first enable **Allow this device to act as a monitoring probe** in [Monitoring > Configure Monitoring](../devices/device-details-monitoring.md).
3. Optionally select a **Network device profile** in the profile picker. Review its checks and choose **Exclude** for checks to omit on this device. Under **Use profile defaults**, clear a setting before entering a local value. Later changes to the profile update inherited values. Devices that previously had multiple profiles retain them until reassigned.
4. Choose **Device type**. Devices with identifiable physical ports show a port diagram under **Interfaces**. Choose **Add check** for each check, including **TCP port** or **SNMP system**. To change an inherited threshold locally, select **Exclude** on the profile check and add your own. Select **Restore** to resume the inherited check.
5. Select **Enabled** and **Create**. Open the device and choose **Edit** to change it, **Save** to apply changes or **Cancel** to discard them. Turn off **Enabled** to keep a draft without checks.

## Availability check

New devices default to **Automatic** with **Alert when offline** on. A name, address and monitoring source are enough to start monitoring. Open **Checks** to see the effective checks and their results.

| Availability check | How the device is monitored |
|---|---|
| Automatic | Ping establishes availability. If ping fails and the device has SNMP credentials, a successful SNMP system reading can confirm that the device is online. |
| Ping only | Only the ping result determines availability. |
| SNMP only | The SNMP system poll determines availability. Choose this for devices that block ICMP. Requires an SNMP credential. |
| None | All assigned checks run independently. No extra ping is scheduled. |

Automatic and Ping only reuse the first assigned Ping check by ID. Without one, the server or selected probe pings every 60 seconds, with a three-second timeout and one retry. Assign a Ping check to customize the interval, severity and alert timing. In Automatic and Ping only modes, a reply that exceeds a latency or packet-loss threshold can open a performance alert while the device stays online. SNMP only uses the existing system collection schedule. The built-in Ping and SNMP only checks open a critical offline alert on the first confirmed failure when alerts are enabled. You can also select a specific assigned Ping, TCP port, HTTP, Internet or SNMP system check.

In Automatic mode, a successful SNMP system poll from the last 60 seconds can confirm availability after a ping failure. Otherwise the monitoring source requests system identity without collecting interfaces again. **Online via SNMP · No ping response** identifies a device that responded only to SNMP. If neither protocol responds, the device goes offline. A missing probe result does not confirm an outage.

Turn off **Alert when offline** to keep tracking availability and pausing dependent checks without opening an offline alert. Other check alerts are independent. If another check fails between availability polls, the server can bring the next availability poll forward to verify the outage before alerting.

When the selected check fails, the device shows **Offline**. Other checks and port polls pause while that failure is current. Only the selected check can open an outage alert, using its own failure duration. Existing alerts remain open and their reminders pause. After connectivity returns, the server polls the other checks again before resuming their notifications. Missing or stale results alone do not establish a failure. A failed parent path shows **Unreachable**. Without a designated check, a recent successful check shows **Online** and a lack of successful readings shows **Unknown**.


Open a network device and select [Dependencies](target-dependencies.md) to view its parents and dependents. Open the [Checks tab](target-checks.md) for effective checks, sources and results. Reassign or remove a probe's devices and services before disabling it.

## Set up SNMP

1. Create a read-only SNMP v2c or v3 entry in [Managed Credentials](../shared-resources/credentials.md).
2. On each target choose the **SNMP credential**, source and **SNMP port** (UDP 161 by default). Save and enable the target. The selected server or probe must be able to reach the device on that port.
3. Set **SNMP polling interval (seconds)** between 30 and 3600. The default is 300 seconds. A credential assigned directly or inherited from a profile enables automatic system, hardware and interface collection. The **Checks** tab shows **Automatic** as the source. In Automatic mode a failed SNMP system poll raises a warning if ping confirms the device is online. In SNMP only mode, the offline alert setting controls outage alerts.
4. To customize SNMP failure alerts, add **SNMP system** directly or through an enabled profile. Its schedule replaces automatic polling. Removing or excluding the last active system check restores automatic polling while a credential is assigned.
5. Open [Checks](target-checks.md) to review the scheduled poll result. Choose [Interfaces](target-interfaces.md) to view discovered interfaces, physical ports and link speeds.

Assigning a credential or changing the address, port or source for a credentialed target requires administrator access and Monitoring Edit. Device type alone does not start polling. If you add an SNMP check to an existing profile, assign credentials to its targets. Checks without a credential show an unknown result.

## SNMP templates

Set **Category** to organize the library. **System description contains** and **System object ID prefix** suggest a matching template during discovery. Review the suggestion before assigning it.

Choose **Add metric** to define a reading. Enter its **Name**, **Metric key** and **Display group**. Choose a **Data source** and **Calculation**. Use **Value OID** for a scalar or **Value column OID** for a table. **Capacity OID** supplies the denominator and **Label column OID** supplies row names. Set **Multiplier**, **Unit** and **Decimal places**. Use **Add label** to associate a numeric **Code** with a **Label**. Choose **Show on overview** and **Record history** separately for each metric. See [SNMP Templates](templates.md) for calculations and testing.

When you first assign an SNMP credential to a device or profile with no template, the editor selects **Generic Switch** for switches and **Generic SNMP** for other device types. You can change the template or clear it to collect only system and interface information. Existing assignments stay in place. Templates run during the SNMP system check and share its timeout. They do not start separate background polls. Assigning and managing templates requires administrator access and Monitoring Edit.

| Template | Readings |
|---|---|
| Generic SNMP | CPU and memory from host resources or Net-SNMP, plus temperature sensors where supported. Scheduled polls skip VLAN and PoE queries. |
| Generic Switch | [Host resources](https://www.rfc-editor.org/rfc/rfc2790.html), [temperature sensors](https://www.rfc-editor.org/rfc/rfc3433.html), port VLANs and PoE totals where supported. |
| Cisco IOS (index 1) | [Five-minute CPU](https://oidref.com/1.3.6.1.4.1.9.9.109.1.1.1.1.8) and [memory pool](https://oidref.com/1.3.6.1.4.1.9.9.48.1.1.1.6) at index 1, plus Cisco temperature sensors, StackWise member MACs, access and native VLANs, and standard PoE totals. Check the indexes on your model. |
| FortiGate | CPU and memory percentages from the [FortiGate system MIB](https://docs.fortinet.com/document/fortigate/latest/fortigate-mib-information-overview/293724/fortigate-system-mibs). |

Choose **New template** with no template selected, or **Copy template** to adapt the selected settings. Enter a unique **Template name**. Enable **Cisco switch discovery** for StackWise member identification and Cisco support in the temperature and VLAN checks. Enable **Host resources**, **Temperature sensors**, **Port VLANs** or **PoE totals** as needed. Leave unsupported options off to reduce polling.

With **Host resources** enabled, scheduled polls try [Net-SNMP](https://www.net-snmp.org/docs/mibs/ucdavis.html) for each missing standard CPU or memory reading without an explicit OID. For example, **Generic SNMP** and **Generic Switch** can use the standard processor load and calculate memory from free and total RAM. This measure includes cached RAM.

Configure vendor readings in [SNMP Templates](templates.md). For vendor readings, enter complete numeric OIDs under 1.3.6.1.2.1 or 1.3.6.1.4.1 without a leading dot. Include the instance, such as .0 for a scalar. Explicit values override the corresponding standard table.

- **CPU % OID** returns a percentage. Select **CPU idle %** if the device reports idle time. CloneDeploy subtracts that value from 100.
- **Memory calculation** accepts **Used percentage**, **Used and free**, **Used and total** or **Free and total**. For pairs, use the same units. CloneDeploy divides used memory by total memory and displays a percentage. It adds used and free to find a missing total or subtracts free from total to find missing usage.
- **Temperature OID** returns a numeric value. Set **Temperature multiplier** to convert to degrees Celsius, such as 0.1 for tenths of a degree.
- **VLAN column OID** takes a PVID column without its row index. Select **Indexed by bridge port** for bridge port numbers or leave it off for interface indexes.
- **PoE power column OID (ifIndex)** takes the column without a row index. The device must index this column by interface index. Set **Power multiplier** to convert to watts, such as 0.001 for milliwatts.

**Save template** creates a reusable entry immediately. Choose **Create** or **Save** on the target to assign it. Canceling the target leaves the saved template available. To revise a shared template, copy it and assign the copy to the intended targets. **Delete** removes an unused custom template. Built-in templates and templates assigned to targets cannot be deleted.

## Choose a check

| Check | Success condition |
|---|---|
| SNMP system | The device responds to a read-only system GET with usable system information. |
| [SNMP value](monitors.md) | A numeric reading is available and meets the configured health condition. |
| Ping | The host replies to an ICMP echo request. The source needs permission to send ping requests. |
| TCP port | A connection opens on the configured port. |
| HTTP / HTTPS | A GET to the configured port and path returns the expected status. Optional expected text must match exactly, including case, within the first 64 KiB of UTF-8 content. |
| TLS certificate expiry | Certificate validation succeeds and the remaining lifetime exceeds the configured threshold in days. The overview shows whole days remaining. **Checks** shows the certificate subject and expiration time in the server’s local time zone when available. |
| DNS resolution | The source queries the selected DNS server for the configured [record type](services.md#dns-resolution). At least one answer must match any configured expected value. Optionally monitor changes to the answer set. |
| Internet connectivity | The selected source pings two to four [test destinations](services.md#internet-connectivity). The check passes when the configured minimum number of destinations reply. |

HTTP requests go directly to the configured endpoint without proxy settings, credentials, cookies or redirect following. Use a hostname that matches the certificate for TLS. Set a timeout from 1 to 30 seconds within the check interval.

## Results and alerts

The list refreshes every 30 seconds. A failed check can appear before its failure duration triggers an [alert](alerts.md). Select the network device in [notification rules](notifications.md) and [maintenance windows](maintenance.md) to cover all its checks. Select a monitoring profile to cover only the checks supplied through that profile. If two profiles include the same check, it runs once per target.

**Unknown** means there is no current result. If a probe stops responding, its dependent checks become unknown. After 90 seconds of detected probe unavailability, one critical probe alert opens. Probe recovery clears that alert. Target checks must run again to establish their own status.

Enable **Record response time history** on a check to graph successful check times in milliseconds. Open the target and choose a range from one hour to 30 days. History is retained for 30 days and charts show samples for the current check configuration. Editing the name or description of a target preserves its charts and active alerts. Changing the address, source, credential binding or enabled state starts a new check history. Adding checks keeps the history of existing checks.
