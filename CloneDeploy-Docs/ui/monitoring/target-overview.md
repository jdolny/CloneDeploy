# Network device overview

The header shows the most recent check and the earliest scheduled check across the device. The checks table shows each check’s own times, assignment source, interval, current result and alert settings. A dash means no time is available. A hardware threshold uses the most recent successful SNMP system reading.

Open **Monitoring > Network Devices** and select a target name. The overview shows its device type, address, source, assigned profiles and individual check results. Check times use the server’s local time zone. Select **Refresh** to request current data or **Edit** to change the target.

## Template metrics

The assigned [SNMP template](templates.md) groups current readings on the overview. Enable **Record history** in a template copy to keep selected metrics on **Performance**. Select **Named metric** or **Table metric** from the browser mapping menu to add custom readings.

## Discover SNMP

Save an [SNMP credential and monitoring source](targets.md) on a target, then open **Overview** and select **Discover SNMP**. You need administrator access, Monitoring View and Monitoring Edit. You can test a disabled target without a profile or template. A designated agent must be connected to the server handling the request. The server never silently substitutes itself for a disconnected probe.

The report shows the current system identity, interface count, CPU, memory, temperature, port VLANs and PoE totals. A Cisco template also checks for stack members. A custom per-port power column adds a count of ports with power readings. The VLAN list shows up to 32 distinct IDs from the returned ports. **Partial results** means the interface snapshot was truncated.

- **Available** means the device returned a usable reading, including zero.
- **No reading** means the tested sources yielded no usable value. Check the SNMP view, instance indexes and device support. A slow device can also exhaust the poll deadline.
- If the system check fails, check the selected source, UDP port and credentials. **Test OID** can test an individual numeric object even when the system group is inaccessible.

Discovery runs the system and interface check with a 15-second timeout. It tries standard hardware tables and honors explicit OIDs on the selected template. The probe can request missing CPU and memory readings together and check temperature separately. The [Net-SNMP](https://www.net-snmp.org/docs/mibs/ucdavis.html) alternatives calculate CPU usage from idle time and non-free memory from free and total RAM. That memory figure can include caches. The [LM-SENSORS](https://ipnetwork-monitor.com/mibs/LM-SENSORS-MIB/lmTempSensorsValue.shtml) alternative tests temperature instance 1 in thousandths of a degree Celsius. Discovery checks these specific sources only.

## Browse and map numeric readings

1. On a saved target, select **SNMP browser**. Choose a **MIB branch** or select **Custom numeric column** and enter a column OID without its row index. Custom columns need at least 11 numeric components under 1.3.6.1.2.1 or 1.3.6.1.4.1.
2. Select **Read branch**. Each request examines up to 128 objects using the configured source and credential. Only numeric values appear. Use **Load more** to continue, up to 1,024 displayed values. Search filters the loaded OIDs, names and values.
3. Choose **Map reading** on a row and select its role. The draft starts with the assigned template if present. You can read another branch to add more readings. Check the units and indexes against the device MIB.
4. Enter a unique **Template name** and select **Save template**. Edit the target, select the saved [template](targets.md) and save the target to use it for scheduled checks. Other targets can reuse the template.

For example, select the UCD-SNMP-MIB memory branch (1.3.6.1.4.1.2021.4) and map memAvailReal as **Free memory OID**. CloneDeploy pairs it with memTotalReal and selects **Free and total**. This explicit mapping is optional when **Host resources** already finds the reading.

## Test a numeric OID

1. Select **Test OID** and enter a **Value OID**. Include the full instance, such as 1.3.6.1.2.1.33.1.2.4.0 for UPS charge. Use digits and dots without a leading dot.
2. Optionally enter a **Capacity OID** for a percentage. Set a **Multiplier** and **Unit** to convert the reading.
3. Select **Read value**. Compare the raw values with the calculated result. The calculation matches an [SNMP value check](monitors.md). For example, 50 out of 200 with a multiplier of 1 gives 25%.
4. Use **Close SNMP results** to dismiss the report. A test never saves a check, changes a template, replaces scheduled inventory or affects alerts. To collect a reading regularly, configure the appropriate template or check separately.

## SNMP system information

A successful [SNMP poll](targets.md) displays the system name, description, object ID, contact, location and SNMP uptime. The [standard system group](https://www.rfc-editor.org/rfc/rfc3418.html#section-4) measures uptime since management services were initialized. It can differ from hardware uptime.

**Last collected** shows when these values were received. If a later check fails, the previous information remains visible with its original timestamp. Missing values appear as a dash.

## Hardware readings

With an [SNMP template](targets.md) assigned, the overview shows CPU, memory, temperature, PoE usage and PoE budget from the last successful system poll. A dash means a reading was unavailable. Missing hardware readings do not cause an availability alert.

The standard host readings average processor loads and calculate the used percentage of physical RAM. Temperature shows the hottest valid Celsius sensor in the first supported table with usable readings. The Cisco template checks [environmental sensors](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-ENVMON-MIB.my), then [Cisco entity sensors](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-ENTITY-SENSOR-MIB.my), then the standard sensor table. If readings are missing on a large stack, check SNMP read permissions and the SNMP system timeout. Interface discovery and hardware collection share the same deadline. [PoE totals](https://www.rfc-editor.org/rfc/rfc3621.html) sum consumption and rated power across power supply groups. See [Interfaces](target-interfaces.md) for individual ports.

## Target status

**Failed** means a check returned a failure. **Unknown** means a current result is unavailable. **Unreachable** means all configured paths through [parent targets](target-dependencies.md) are down. Disabled targets are excluded from polling.

## TLS certificate expiry

**Days remaining** is measured at the last check. A value of zero means fewer than 24 hours remain. Negative values indicate an expired certificate. **Certificate subject** identifies the presented leaf certificate and **Expires** shows its expiration date and time. The subject can include a wildcard or several distinguished name fields. An empty subject falls back to the certificate’s DNS name when available.

Review the check status alongside the dates. An invalid certificate can still have time remaining. A validation failure remains a failed check even when the certificate details are available.

## Service identity and time

TLS checks show the issuer, hostname match and SHA-256 fingerprint when a certificate is available. SSH checks show the host key fingerprint. When change alerts are enabled, compare the baseline and current fingerprints. After verifying a planned change, select **Accept fingerprint** with Monitoring Edit permission. A fresh check and the configured healthy duration determine recovery. An invalid TLS certificate still fails validation.

For NTP, a positive clock offset means the remote clock is ahead of the monitoring source. Compare readings from multiple servers if the source's own clock may be wrong.

## DNS results

For [DNS resolution](services.md#dns-resolution), review the record type, resolver and **Resolved values**. When the answer set changes, compare it with **Baseline**. If you have Monitoring Edit permission and the change is intentional, select **Accept baseline**. Refresh the page if the check has run again since you opened it.
