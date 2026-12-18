# Monitors

Open **Monitoring > Monitors** to define reusable checks. A monitor describes what to measure and how to evaluate it. Use [Monitoring Profiles](profiles.md) to choose devices. Creating a monitor on its own does not assign it to any device.

## Create a monitor

Choose **New Monitor**. Enter a unique **Name** and an optional **Description**. Choose a **Category** and **Monitor type**. The editor shows the supported platforms and the settings for that check. Changing the type resets its specific settings. Review them before saving.

| Category | Checks | Settings |
|---|---|---|
| Performance | CPU utilization, memory utilization, disk space used, network utilization | Warning, critical and recovery percentages, optional history |
| Availability | Service stopped, process missing | Service name or process name |
| Security | Local group membership changed | Local group name, members added, members removed |
| Security | Failed login attempts | Occurrence count and time window (minutes) |
| Security | Firewall disabled, firewall rules changed | Severity and timing |
| Files and configuration | File missing, file changed | File path |
| Log monitoring | Log file pattern, system journal pattern | Pattern, match mode, occurrence count and time window. A log file also requires a file path. |
| Log monitoring | Windows Event Log | Event log channel, event ID, occurrence count and time window |

For example, choose **Security** and **Local group membership changed**. Enter the local group name, such as **Administrators** on an English Windows installation. Select **Members added**, **Members removed**, or both. Choose **Critical** for severity. Assign this check through a profile targeting machines that use that group name.

Log patterns use literal text by default. Select **Regular expression** for a non-backtracking pattern of up to 512 characters. For counted events, the occurrence count is the number of matches required within the time window. Set the alert duration to zero to trigger at the first qualifying sample.

## Timing and reporting

Performance checks use percentages. For example, a disk warning at 90% used corresponds to 10% free space. Other checks use a fixed **Severity** of Warning or Critical and always use **Alerts only**.

| Setting | Purpose | Default |
|---|---|---|
| Sample interval (seconds) | Time between measurements, from 10 to 3600 seconds | 30 |
| Warning (%) | Lower alert threshold | 85 |
| Critical (%) | Higher alert threshold | 95 |
| Alert duration (seconds) | How long a threshold must be reached before alerting | 300 |
| Recovery (%) | Utilization must fall to this level or lower to recover | 75 |
| Recovery duration (seconds) | How long recovery must last before clearing an alert | 120 |
| Reporting | **Alerts only** omits scheduled history. **Alerts and history** includes periodic summaries. | Alerts only |
| Reporting interval (minutes) | Summary interval, from 1 to 1440 minutes and at least as long as the sample interval | 5 |

For performance checks, choose recovery below warning and warning below critical. An alert can escalate from warning to critical. It retains the highest severity until the recovery condition is sustained. An unavailable sample interrupts timing without clearing an active alert. Both durations accept 0 to 86400 seconds. Zero requests immediate evaluation at the next sample.

Select **Create** to save the new monitor. Open its name to make changes and select **Save**. Changes apply to every profile using the monitor. **Cancel** discards edits. Remove a monitor from all profiles before deleting it.

## Assignments and permissions

In **Monitoring Profiles**, choose the platforms, monitors, device groups and devices. Leave **Enabled** off while preparing a profile. Monitoring View allows inspection of monitors and assignments. Monitoring Edit also allows changes when combined with View.
