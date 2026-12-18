# Network Targets

Open **Monitoring > Network Targets** to check a host or service from the CloneDeploy server or a designated agent. The target itself does not need an agent. For example, check a branch router from a server at that branch.

## Set up a target

1. In [Monitors](monitors.md), create a **Network** monitor. Choose the check, sample interval, timeout, severity and failure and recovery durations.
2. In [Monitoring Profiles](profiles.md), create a **Network monitoring profile**, add the network monitors and enable the profile.
3. To check from a Windows, macOS or Linux agent, open the device's [Monitoring tab](../devices/device-details-monitoring.md) and enable **Allow this device to act as a monitoring probe**. Choose an always-on device that can reach the target. Skip this step for server checks.
4. Select **New Network Target**. Select **Device type** to classify a switch, router, firewall, access point, UPS, printer, generic SNMP device or generic host. This selection is for identification. Enter a unique **Name**, optional **Description** and one **IP address or hostname**. Enter the host alone, without a scheme, port, path or credentials. Loopback, link-local and multicast destinations are blocked.
5. Choose the **Monitoring source**. In **Network monitoring profiles**, select a result so its name appears below the field. Select **Enabled** and **Create**. To save a target before assigning a profile, leave **Enabled** off. Both the target and a matching profile must be enabled for checks to run.

Choose [Network Map](network-map.md) to trace connections and view the status of each parent check. Open a target to inspect individual results and the last check time in UTC. See [Overview](target-overview.md), [Interfaces](target-interfaces.md), [Performance](target-performance.md), [Active Alerts](target-alerts.md) and [Dependencies](target-dependencies.md). Choose **Edit** to change settings. Use **Save** to apply changes or **Cancel** to discard edits. Disable the target to pause checks. Deleting a target removes its check state and response time samples. Reassign or remove all targets using a probe before turning off that probe.

## Set up SNMP

1. Create a read-only SNMP v2c or v3 entry in [Managed Credentials](../shared-resources/credentials.md).
2. Create an **SNMP system** network monitor and add it to an enabled network profile.
3. On each target choose the profile, **SNMP credential**, source and **SNMP port** (UDP 161 by default). Save and enable the target. The selected server or probe must be able to reach the device on that port.
4. Open the [target overview](target-overview.md) and choose **Discover SNMP** for a one-time check or **Test OID** for an individual numeric reading. Choose [Interfaces](target-interfaces.md) to view discovered interfaces, switch ports and link speeds.

Assigning a credential or changing the address, port or source for a credentialed target requires administrator access and Monitoring Edit. Device type alone does not start polling. If you add an SNMP check to an existing profile, assign credentials to its targets. Checks without a credential show an unknown result.

## SNMP templates

After selecting a credential, choose an optional **SNMP template**. Leave it unset to collect system and interface information alone. Templates run during the SNMP system check and share its timeout. They do not start separate background polls. Assigning and managing templates requires administrator access and Monitoring Edit.

| Template | Readings |
|---|---|
| Generic Switch | [Host resources](https://www.rfc-editor.org/rfc/rfc2790.html), [temperature sensors](https://www.rfc-editor.org/rfc/rfc3433.html), port VLANs and PoE totals where supported. |
| Cisco IOS (index 1) | [Five-minute CPU](https://oidref.com/1.3.6.1.4.1.9.9.109.1.1.1.1.8) and [memory pool](https://oidref.com/1.3.6.1.4.1.9.9.48.1.1.1.6) at index 1, plus Cisco temperature sensors, StackWise member MACs, access and native VLANs, and standard PoE totals. Check the indexes on your model. |
| FortiGate | CPU and memory percentages from the [FortiGate system MIB](https://docs.fortinet.com/document/fortigate/latest/fortigate-mib-information-overview/293724/fortigate-system-mibs). |

Choose **New template** with no template selected, or **Copy template** to adapt the selected settings. Enter a unique **Template name**. Enable **Cisco switch discovery** for StackWise member identification and Cisco support in the temperature and VLAN checks. Enable **Host resources**, **Temperature sensors**, **Port VLANs** or **PoE totals** as needed. Leave unsupported options off to reduce polling.

With **Host resources** enabled, scheduled polls try [Net-SNMP](https://www.net-snmp.org/docs/mibs/ucdavis.html) for each missing standard CPU or memory reading without an explicit OID. For example, **Generic Switch** can use the standard processor load and calculate memory from free and total RAM. This measure includes cached RAM.

Use the [SNMP browser](target-overview.md) to map readings from a saved device. For vendor readings, enter complete numeric OIDs under 1.3.6.1.2.1 or 1.3.6.1.4.1 without a leading dot. Include the instance, such as .0 for a scalar. Explicit values override the corresponding standard table.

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
| TLS certificate expiry | Certificate validation succeeds and the remaining lifetime exceeds the configured threshold in days. |
| DNS resolution | The source resolves the hostname. If an expected IP address is set, at least one result must match it. |
| Internet connectivity | The configured host returns a 200–399 response to an HTTPS GET on port 443 at the root path. Choose a stable external host reachable from the source. |

HTTP requests go directly to the configured endpoint without proxy settings, credentials, cookies or redirect following. Use a hostname that matches the certificate for TLS. Set a timeout from 1 to 30 seconds within the sample interval.

## Results and alerts

The list refreshes every 30 seconds. A failed check can appear before its failure duration triggers an [alert](alerts.md). Use the network profile in [notification rules](notifications.md) and maintenance windows. If two profiles include the same monitor, it runs once per target.

**Unknown** means there is no current result. If a probe stops responding, its dependent checks become unknown. After 90 seconds of detected probe unavailability, one critical probe alert opens. Probe recovery clears that alert. Target checks must run again to establish their own status.

Enable **Record response time history** on a monitor to graph successful check times in milliseconds. Open the target and choose a range from one hour to 30 days. History is retained for 30 days and charts show samples for the current check configuration. Editing the name or description of a target preserves its charts and active alerts. Changing the address, source, profile assignments or enabled state starts a new check history.
