# Network target overview

Open **Monitoring > Network Targets** and select a target name. The overview shows its device type, address, source, assigned profiles and individual check results. Check times use UTC. Select **Refresh** to request current data or **Edit** to change the target.

## SNMP system information

A successful [SNMP system check](targets.md) displays the system name, description, object ID, contact, location and SNMP uptime. The [standard system group](https://www.rfc-editor.org/rfc/rfc3418.html#section-4) measures uptime since management services were initialized. It can differ from hardware uptime.

**Last collected** shows when these values were received. If a later check fails, the previous information remains visible with its original timestamp. Missing values appear as a dash.

## Target status

**Failed** means a check returned a failure. **Unknown** means a current result is unavailable. **Unreachable** means all configured paths through [parent targets](target-dependencies.md) are down. Disabled targets are excluded from polling.
