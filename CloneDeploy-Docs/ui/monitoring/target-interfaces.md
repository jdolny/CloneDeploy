# Network target interfaces

Open **Monitoring > Network Devices**, select an SNMP target and choose **Interfaces**. Assigning an SNMP credential enables [scheduled collection](targets.md) of interface information. An explicit SNMP system check takes over that schedule. Refresh the target to display the latest saved result.

## Port diagram

Switches, firewalls and other SNMP devices with identifiable physical ports share the same diagram. Use **Status** or **Speed** to color the port diagram. Select a port to open a dialog with its name, interface index, type, description, alias, administrative status, operational status and reported link speed. A dot marks a monitored port. Choose **Cancel** to discard changes or **Close** with view-only access.

Ports are grouped and numbered from interface names such as `Gi1/0/24`. The diagram is a logical view. Its position and ordering can differ from the physical chassis. The diagram uses reported connector information when present and falls back to common Ethernet interface types. Use **Search interfaces** to find any interface, including virtual interfaces and ports missing from the diagram. Select a search result to open the same dialog.

## Interface table

If no physical ports can be identified, the device shows an interface table. Search by name, index, alias, description, speed or status. Select an interface name to view details. Click a column heading to sort.

- **Administrative status** shows the configured state. A disabled port is shown separately from a port with no link.
- **Operational status** shows the state reported by the device. An unused port can be down without raising an alert.
- **Link speed** is the device's reported speed. A dash means a value was unavailable. This field does not measure bandwidth usage.

## Port monitoring

Port monitoring starts disabled. Choose a port in the diagram or select its name in the table. Under **Port monitoring**, choose the settings and select **Save**. For multiple ports in the diagram, choose **Select ports**, then select ports on the diagram or from search results. In the table view, select the checkboxes instead. Choose **Port monitoring**, review the selected interfaces, then choose **Apply to selected ports**. This replaces the monitoring settings for every selected interface. Clear all monitoring switches and save to stop extra polling. Editing requires Monitoring Edit.

Each selected interface is polled separately from the discovery list, using the target's source and SNMP credential. The **Check interval (seconds)** defaults to 60 and accepts 30 to 3,600 seconds. Polls pause when the target is unreachable or the SNMP system check has no current successful result.

### Bandwidth

Enable **Monitor bandwidth** for current inbound and outbound rates. Enable **Record bandwidth history** to save readings for 30 days. Select **View bandwidth** on a monitored interface or open [Performance > Bandwidth](target-bandwidth.md) to view both directions on one graph. Choose a range from one hour to 30 days. Longer ranges show bucket averages. Peak values use the largest recorded rate in each direction.

For an internet uplink, enter the circuit speeds in **Inbound capacity (Mbps)** and **Outbound capacity (Mbps)**. Leave either blank to use the reported link speed in that direction. For example, use 2,000 Mbps for a 2 Gbps circuit connected to a 10 Gbps switch port. Inbound traffic enters the monitored interface and outbound traffic leaves it.

The higher of the two utilization percentages determines the displayed value and alerts. The port diagram's **Utilization** view uses fixed color bands. Hover over a port for its actual percentage. The [monitoring overview](overview.md) lists bandwidth-enabled ports with links to their charts.

Rates require two consecutive valid counter readings. A dash or gap can occur after a restart, a counter discontinuity, a link change or missing readings. The check prefers 64-bit counters. It skips ambiguous 32-bit intervals where multiple wraps are possible. Only interfaces with **Monitor bandwidth** enabled request traffic counters.

### Alerts

**Failure duration (seconds)** applies to each selected condition. Set it to zero for the first qualifying observation. With a longer duration, the condition must persist across samples.

- **Alert when link is down** opens a critical alert for an enabled interface with a down, lower-layer-down or absent link. Administratively disabled ports are excluded.
- **Alert on high utilization** uses **Warning threshold (%)** and **Critical threshold (%)**, initially 75 and 90. Choose a warning threshold below the critical threshold.
- **Alert on speed change** compares an active link with **Expected speed (Mbps)**. Leave the field blank to use each port's discovered speed when saving.
- **Alert on errors or discards** uses the combined increase in inbound and outbound errors and discards. Set **Errors and discards per sample** to the minimum increase for each qualifying interval.

Speed changes and errors open warning alerts. Each condition recovers independently. Choose the network device in [notification rules](notifications.md) and [maintenance windows](maintenance.md) to include its interface alerts. A profile that supplies the SNMP system check also covers its interface alerts. An unavailable reading does not close an existing incident.

When an interface is renumbered or renamed, verify its monitoring settings before continuing. The poller matches the destination, interface index, name and type to prevent attributing traffic to a different interface.

## Collection

The server or designated probe reads the standard [IF-MIB interface tables](https://www.rfc-editor.org/rfc/rfc2863.html) using read-only SNMP GETBULK requests. Allow the SNMP account to read these tables. If the system check succeeds but no interfaces appear, check access to the interface tables and the check timeout.

**Last collected** is the time of the saved interface reading. **Last known status** means the data may be stale. An unavailable table or interrupted poll leaves the earlier reading in place. **Partial results** indicates the interface count, polling request limit or message size limit was reached. Each snapshot holds up to 1,024 interfaces. Only the most recent successful interface list for each target and check is kept. Bandwidth history is stored separately.

## Cisco stack members

The Cisco template reads the current member number and base MAC from the [StackWise table](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-STACKWISE-MIB.my). For example, Gi1/0/12 belongs to member 1 and Gi2/0/12 belongs to member 2. Match the MAC next to the port group to the switch label. A group without a recognizable member number keeps its original heading. Member addresses are separate from the stack management address and the MAC addresses learned on a port.

## VLANs and port power

Enable **Port VLANs** in the [SNMP template](targets.md) to display the [PVID](https://www.rfc-editor.org/rfc/rfc4363.html) for untagged traffic. The probe maps [bridge ports to interface indexes](https://www.rfc-editor.org/rfc/rfc4188.html) and omits ambiguous mappings. With **Cisco switch discovery**, the probe checks the [access VLAN](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-VLAN-MEMBERSHIP-MIB.my) and the [native VLAN of an active trunk](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-VTP-MIB.my) by interface index. The standard PVID fills gaps where available.

For a device-specific PVID, enter **VLAN column OID** without the row index. The default index is the interface index. Select **Indexed by bridge port** if the device uses bridge port numbers. When mapping a row in the [SNMP browser](target-overview.md), CloneDeploy removes the final index for you.

Turn on **Port VLANs** above the port map to show VLAN IDs. A T prefix identifies a trunk, so T20 means native VLAN 20. Hover over a port or select it for details. The VLAN details distinguish access, trunk native and standard PVID readings. Tagged trunk membership is outside this view.

**PoE (W)** appears when the template supplies an interface-indexed power column and the device reports a valid value. Device-wide PoE totals appear on the [overview](target-overview.md). The table hides columns with no readings.
