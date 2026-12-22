# Network device and service overview

Open **Monitoring > Network Devices** or **Monitoring > Services** and select a name. **Overview** shows current health and key readings. The header shows the most recent check and the earliest scheduled check in the server's local time zone. A dash means no time is available.

Select [Checks](target-checks.md) for individual results, thresholds, schedules and service details. Select **Refresh** for current data or **Edit** to change the configuration.

## Template metrics

The assigned [SNMP template](templates.md) groups current readings on the overview. Enable **Record history** in a template copy to keep selected metrics on **Performance**. Choose **Add metric** in the template editor to include custom readings.

## SNMP system information

A successful [SNMP poll](targets.md) displays the system name, description, object ID, contact, location and SNMP uptime. The [standard system group](https://www.rfc-editor.org/rfc/rfc3418.html#section-4) measures uptime since management services were initialized. It can differ from hardware uptime.

**Last collected** shows when these values were received. If a later check fails, the previous information remains visible with its original timestamp. Missing values appear as a dash.

## Hardware readings

With an [SNMP template](targets.md) assigned, the overview shows CPU, memory, temperature, PoE usage and PoE budget from the last successful system poll. A dash means a reading was unavailable. Missing hardware readings do not cause an availability alert.

The standard host readings average processor loads and calculate the used percentage of physical RAM. Temperature shows the hottest valid Celsius sensor in the first supported table with usable readings. The Cisco template checks [environmental sensors](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-ENVMON-MIB.my), then [Cisco entity sensors](https://github.com/cisco/cisco-mibs/blob/main/v2/CISCO-ENTITY-SENSOR-MIB.my), then the standard sensor table. If readings are missing on a large stack, check SNMP read permissions and the SNMP system timeout. Interface discovery and hardware collection share the same deadline. [PoE totals](https://www.rfc-editor.org/rfc/rfc3621.html) sum consumption and rated power across power supply groups. See [Interfaces](target-interfaces.md) for individual ports.

## Target status

**Status** shows [overall health](overview.md). **Warning** and **Critical** reflect open alerts, including port alerts. **Offline** means the designated availability check failed. **Unknown** indicates missing or stale data with no open alert. Services show the most recent check outcome under **Last result**.

Numeric checks show **Normal**, **Threshold exceeded** or **No data**. A reading can cross a threshold before the configured alert duration elapses. The check result can return to normal while an alert waits for its recovery duration.

**Unreachable** means all configured paths through [parent targets](target-dependencies.md) are down. Disabled targets are excluded from polling.
