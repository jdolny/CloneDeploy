# Monitors

Open **Monitoring > Monitors** to define reusable checks. A monitor describes what to measure and how to evaluate it. Use [Monitoring Profiles](profiles.md) to choose devices. Creating a monitor on its own does not assign it to any device.

## Create a monitor

Choose **New Monitor**. Enter a unique **Name** and an optional **Description**. Choose a **Category** and **Monitor type**. The editor shows the supported platforms and the settings for that check. Changing the type resets its specific settings. Review them before saving.

| Category | Checks | Settings |
|---|---|---|
| Performance | CPU utilization, memory utilization, disk space used, network utilization | Warning, critical and recovery percentages, optional history |
| Availability | Device offline | Offline duration (seconds), recovery duration, severity and sample interval |
| Availability | Service stopped, process missing | Service name or process name |
| Security | Local group membership changed | Local group name, members added, members removed |
| Security | Failed login attempts | Occurrence count and time window (minutes) |
| Security | Firewall disabled, firewall rules changed | Severity and timing |
| Files and configuration | File missing, file changed | File path |
| Log monitoring | Log file pattern, system journal pattern | Pattern, match mode, occurrence count and time window. A log file also requires a file path. |
| Log monitoring | Windows Event Log | Event log channel, event ID, occurrence count and time window |

For example, choose **Security** and **Local group membership changed**. Enter the local group name, such as **Administrators** on an English Windows installation. Select **Members added**, **Members removed**, or both. Choose **Critical** for severity. Assign this check through a profile targeting machines that use that group name.

Log patterns use literal text by default. Select **Regular expression** for a non-backtracking pattern of up to 512 characters. For counted events, the occurrence count is the number of matches required within the time window. Set the alert duration to zero to trigger at the first qualifying sample.

## Performance collection

The Windows, macOS and Linux agents collect the four performance checks below. The server also evaluates Device offline. Other types currently support configuration only.

| Monitor | Measurement |
|---|---|
| CPU utilization | Percentage of CPU time spent busy across processors between samples. Linux treats I/O wait as idle. |
| Memory utilization | Physical memory in use. Windows uses available physical memory, Linux uses MemAvailable, and macOS estimates available memory from free and inactive pages. |
| Disk space used | Percentage of the system volume unavailable to the agent. This is the Windows system drive, the macOS data volume or the Linux root filesystem. |
| Network utilization | Highest percentage of link speed used in either direction across active interfaces with a known speed. Loopback and tunnel interfaces are excluded. |

CPU and network checks need two readings to establish a rate. A disconnected interface or unknown link speed does not count as zero usage.

## Device offline

Under **Availability**, select **Device offline**. Assign it to an enabled [monitoring profile](profiles.md) for devices expected to stay online. Only devices assigned this check can trigger a Device offline alert on the [overview](overview.md). The server uses the existing agent connection heartbeat and recent check-ins. It does not ping devices or require an extra agent request.

The default severity is Critical. The **Offline duration (seconds)** defaults to 300. The absence timer starts when the server first observes no current connection or recent check-in, allowing 90 seconds for presence to expire. A server restart restarts the absence timer for devices without an open alert. Set a recovery duration if a device must stay online before the alert clears. An open alert remains visible under [Active Alerts](alerts.md).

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

## Delivery and retention

At check-in, the agent receives its assigned performance monitors. The agent evaluates samples locally. **Alerts only** sends a report when a warning or critical condition starts, escalates or recovers. **Alerts and history** also sends minimum, average, maximum and sample count at the first sample on or after the reporting interval. Checks due together share readings.

An agent can queue up to 512 unsent reports in memory. During an outage it retries automatically and gives alert changes priority over summaries. Restarting the agent discards unsent reports and partial summaries. The server retains readings for 30 days and keeps open alert levels separately. Alert changes are recorded on the server. This collection step does not send notification emails.

## Assignments and permissions

In **Monitoring Profiles**, choose the platforms, monitors, device groups and devices. Leave **Enabled** off while preparing a profile. Monitoring View allows inspection of monitors and assignments. Monitoring Edit also allows changes when combined with View.
