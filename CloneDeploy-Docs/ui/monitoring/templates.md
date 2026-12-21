# SNMP Templates

Open **Monitoring > Configuration > SNMP Templates** with administrator access and Monitoring Edit. A template describes which readings automatic SNMP collection and explicit **SNMP system** checks gather. One template can serve many devices. Monitoring profiles assign the template and checks together.

## Choose and test a template

1. Save a [network device](targets.md) with its SNMP credential, address and monitoring source. On **Overview**, run **Discover SNMP**. Suggested templates match the system object ID prefix or text in the system description. Confirm the match before assigning it.
2. Open **SNMP Templates**. Search by name, category, reading or metric OID. Select the template name to review its readings and test it. Choose **Copy template** to customize it. You can also start with **New template** or **Import JSON**.
3. Select a **Test device** and choose **Test template**. The test uses the saved device’s credential, port and monitoring source. It leaves its assignment, saved readings, history and alerts unchanged. A dash indicates an unavailable reading. Check the SNMP view, device model, indexes and permissions.
4. To reuse the original template, choose **Cancel** and select it on the device or profile. To save changes, give the copy a unique **Template name**, choose **Save template** and assign the new copy.
5. Review the next scheduled reading under **Overview**. Use **Performance** for history and **Alerts** for incidents. Built-in templates and templates assigned to devices or profiles cannot be deleted.

## Library

| Device | Starting template and readings |
|---|---|
| General hardware | Generic SNMP for CPU, memory and temperature. Hardware sensors adds individual LM-SENSORS-MIB temperatures. |
| Switches and access points | Generic Switch, Cisco IOS (index 1) or Ubiquiti UniFi. Check stack, VLAN, power and wireless client support on the device. |
| Firewalls | pfSense for packet filtering and state usage, Cisco ASA or SonicWall for connections, FortiGate for sessions. |
| Power | APC Smart-UPS or CyberPower for battery charge and standard UPS runtime and power source. |
| Printers | Generic Printer for indexed supply levels and lifetime counters. Check whether a supply reports remaining material or waste container fill. |
| Storage | Synology or QNAP for hardware and indexed Host Resources storage readings. |

Models and firmware can implement different parts of a MIB. On the [SNMP browser](target-overview.md), use **Named metric** for one exact OID or **Table metric** for all indexes under a value column. Select the numeric column itself as the root before mapping a table.

## Add a metric

Use **Add metric** and expand the new row. Enter a display name, group and unique key. Keys can contain up to 48 ASCII letters, digits, underscores or hyphens. Use **Show on overview** for current values. Turn on **Record history** only for readings that need graphs. Each discovered row can create its own series. History uses the same 30-day retention as other network samples.

| Data source | Configuration |
|---|---|
| Single OID | Include the complete instance, including the final zero for a scalar. |
| Table column | Use the column OID without the index. Optional capacity and label columns join by matching index, including indexes such as `1.2`. The overview shows the row index for alerts. |
| CPU, memory, temperature or power | Enable the corresponding hardware collection option above the metric list. These sources reuse hardware readings. |

**Value** uses the reported number. Percentage calculations divide the value by its total, subtract the resulting percentage from 100, or divide used by used plus free. **Counter per second** needs two scheduled observations. A reset or excessive gap starts a new baseline. **Average**, **Minimum** and **Maximum** combine numeric rows into a single reading. The multiplier applies after calculation. Decimal places and value labels affect display only. For a status, use **Add label** to associate each numeric code with its meaning.

Templates allow up to 48 metrics, including eight table mappings. Each column is limited to 128 rows. A poll returns up to 256 mapped readings within its timeout and message budget. **Partial results** indicates a collection limit. Polling retries missing readings periodically. Discovery and template tests request fresh readings.

## Example — pfSense

The [pfSense SNMP service](https://docs.netgate.com/pfsense/en/latest/services/snmp.html) exposes packet filter statistics through the PF module. The built-in template reads active states from `1.3.6.1.4.1.12325.1.200.1.3.1.0` and the limit from `1.3.6.1.4.1.12325.1.200.1.5.1.0`. **State utilization** divides active states by that limit and multiplies by 100. The limit varies by firewall.

To open an alert above 85%, add an **SNMP value** check directly or through a network profile. Select **SNMP template metric**, choose the assigned template’s **State utilization**, set **Above** and enter **85**. Use 300 seconds for a five-minute delay. The check evaluates the latest fresh inventory reading without an extra GET. After switching to a template copy, select the copy’s metric in the check.

## Share templates

**Export JSON** downloads the name, format version and mappings. Review any custom text before sharing. Credentials, device assignments, readings and alert rules are separate. **Import JSON** accepts version 1 and 2 files up to 512 KiB. Review and test the draft before saving. **Cancel** discards it.
