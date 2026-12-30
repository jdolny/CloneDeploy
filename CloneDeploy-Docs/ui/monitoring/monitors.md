# Checks

Choose **Add check** on **Devices > Configure Monitoring**, **Network Devices** or a monitoring profile. Choose the check type and adjust the defaults. Leave the name blank to use the check type as its name. You can use the same name on different devices. The table shows each interval and any percentage thresholds. Use the edit or delete button on a row, then save the device or profile to apply your changes. To reuse a configuration, add checks to a profile and assign it to multiple devices.

<div class="ui-controls-spacer"></div>

When creating a **Network device profile**, choose the **Device type** and optional **SNMP credential**, **SNMP port** and **SNMP template**. For agent checks, select **Devices** or **Device Groups** when assigning the profile.

## Service checks

For **Internet connectivity**, enter two to four **Test destinations**. Choose **Add destination** to add another host. Set **Minimum successful destinations** and choose whether to **Record latency and packet loss history**. See **Internet connectivity** for timing and results.

Choose **Services** and select **New Service**. Enter a **Name**, **IP address or hostname** (or **Host or URL** for HTTP) and **Monitoring source**. Choose a **Check type** and configure its settings below. Select **Enabled** and **Create**. Use **Save** on an existing service or **Cancel** to discard changes.

Set **Alert after failing for (seconds)** to require consecutive failed checks for that long before opening an alert. Set **Resolve after healthy for (seconds)** to require consecutive successful checks for that long before clearing it. A value of zero acts on the first qualifying result.

## Network checks

For switch thresholds, assign an **SNMP credential** and a hardware template to the device. Then select **Add check**, choose **SNMP value** and select an SNMP system **Reading preset** for CPU, memory, temperature or PoE budget used. Set the comparison, threshold and severity. The server uses the latest successful inventory reading without another SNMP request. A missing or stale reading has no threshold result. Match the check interval to the SNMP system interval for a fresh reading on each evaluation.


An assigned credential starts automatic collection every five minutes by default. Add **SNMP system** for failure alerts or custom timeout and retry settings. This check takes over collection. Select a check interval (default 300 seconds) and **Retries** (zero to two, default one). The timeout is the total budget for the poll, shared across attempts, including SNMPv3 engine discovery. Assign a credential and UDP port on the network target. The check also collects interface status and speed within its timeout.

Set **Timeout (seconds)** between 1 and 30 within the check interval. For HTTP / HTTPS and DNS services, enable **Record response time history**. For ping and internet checks, use **Record latency and packet loss history**. For NTP, enable **Record clock offset history**. The **Performance** tab appears only when the service records history. TCP, HTTP and certificate checks use the specified **Port**.

For **Services**, the check type determines which fields appear.

- Set **Maximum response time (ms)** and **Maximum packet loss (%)** for latency and loss alerts. For NTP, set **Maximum clock offset (ms)**.
- Set **TCP banner contains** for a text match. For an API, use **JSON field path** with **Expected JSON value**. Use **Public request headers** for nonsecret metadata and **Follow same-origin redirects** for redirects within the endpoint.
- Choose **HTTPS authentication** and select a **Managed credential** to test a protected API. SMB requires a credential and **Share name**. RADIUS uses the credential password as its shared secret. LDAPS accepts an optional credential.
- Enable **Alert on host key changes** for SSH or **Alert on certificate replacement** for TLS. Review changed fingerprints on the overview.

For web checks, choose **HTTPS** for TLS, set **Request path** starting with a slash, and specify **Expected HTTP status**. In **Response contains (case-sensitive)**, enter text to find anywhere in the first 64 KB of the response body. Leave it blank to skip the text check. For certificate checks, set **Alert when days remaining are at or below** to the renewal threshold. For **DNS resolution**, choose **Record type** and optionally specify the **DNS server** IP address. Under **Match**, choose **Exact** or **Contains**. Leave **Expected value** empty to accept any answer of the selected type. Enable **Alert on record changes** to compare the complete set of answers with the first successful result.

## SNMP values

Choose **Network** and **SNMP value**. Creating or changing an OID check requires administrator access and Monitoring Edit. Pick a **Reading preset** or **Custom**, then assign the check directly or through a network profile. Assign a read-only SNMP credential to the target. Direct OID checks make one GET per attempt using the target's source and port. The default interval is five minutes. Hardware presets and **SNMP template metric** checks reuse the latest fresh **SNMP system** inventory. Choose a template metric from the assigned template and enter the exact **Row index** for an indexed metric. Use the underlying numeric value for thresholds even when the overview shows a status label.

**[UPS battery charge, runtime or output source](https://www.rfc-editor.org/rfc/rfc1628.html)**

Alert below 30% charge, below 10 minutes of runtime, or when the output source equals 5 (battery). Select one reading per check.

**[Printer supply level](https://www.rfc-editor.org/rfc/rfc3805.html)**

Alert below 15%. The default indexes are device 1 and supply 1. Match the last two numbers of both OIDs to the intended cartridge. A waste container reports its fill level, so choose an upper threshold for it.

**Printer lifetime count**

Device 1, marker 1. Check the printer's counter unit before labeling this as pages or impressions.

**[UniFi AP connected clients](https://mibs.librenms.org/object/ubnt/UBNT-UniFi-MIB/unifiVapNumStations/)**

Stations on one virtual AP. Replace the last index with the desired virtual AP index.

**[FortiGate active sessions](https://docs.fortinet.com/document/fortigate/latest/fortigate-mib-information-overview/293724/fortigate-system-mibs)**

Current session count.

Changing presets replaces the reading fields and threshold. For **Value OID**, enter a numeric instance under 1.3.6.1.2.1 or 1.3.6.1.4.1 without a leading dot. Include .0 for scalars. Integer, gauge and counter readings are supported. Counters show their current total.

An optional **Capacity OID** converts the value to a percentage of capacity. The **Multiplier** applies after conversion. Set **Unit** for display. For example, a temperature in tenths of degrees uses a multiplier of 0.1 and °C.

Choose **Alert when** and set the **Threshold**, severity, failure duration and healthy duration. **Above** and **Below** are strict comparisons. **Equal to** and **Not equal to** work well for numeric states. Choose **No threshold** for observation alone. Enable **Record value history** for a performance chart.

Missing or nonnumeric readings and invalid capacity ratios interrupt the threshold timer and leave an existing alert open. Pair the check with a ping or SNMP system check for availability alerts.

## Create a check

Choose **Add check**. Optionally enter a **Name** and **Description**. Choose a **Category** and **Check type**. The editor shows the settings for that check. Profile platform selections and check compatibility determine which agents receive it. Changing the type resets its specific settings. Review them before saving.

**Network**

- **Checks** SNMP system, SNMP value, ping, TCP port, HTTP / HTTPS, TLS certificate expiry, DNS resolution, internet connectivity
- **Settings** Timeout, severity, optional response time history and check settings

**Performance**

- **Checks** CPU utilization, memory utilization, disk space used, network utilization, Linux load average
- **Settings** Warning, critical and recovery thresholds, optional history

**Availability**

- **Checks** Device offline
- **Settings** Offline duration (seconds), healthy duration, severity and check interval

**Availability**

- **Checks** Service stopped, process missing
- **Settings** Service name or process name

**Custom**

- **Checks** Script
- **Settings** Monitoring script per platform, timeout, consecutive failures and successes, **Unknown and execution error severity**

**Security**

- **Checks** Local group membership changed
- **Settings** Local group name, members added, members removed

**Security**

- **Checks** Failed login attempts
- **Settings** Occurrence count and time window (minutes)

**Security**

- **Checks** Firewall disabled, firewall rules changed
- **Settings** Severity and timing

**Files and configuration**

- **Checks** File missing, file changed
- **Settings** File path

**Log monitoring**

- **Checks** Log file pattern, system journal pattern
- **Settings** Pattern, match mode, occurrence count and time window. A log file also requires a file path.

**Log monitoring**

- **Checks** Windows Event Log
- **Settings** Event log channel, event ID, occurrence count and time window

For example, choose **Security** and **Local group membership changed**. Enter the local group name, such as **Administrators** on an English Windows installation. Select **Members added**, **Members removed**, or both. Choose **Critical** for severity. Assign this check through a profile targeting machines that use that group name.

Log patterns use literal text by default. Select **Regular expression** for a non-backtracking pattern of up to 512 characters. For counted events, the occurrence count is the number of matches required within the time window. Set the failure duration to zero to trigger at the first qualifying sample.

## Performance collection

Windows, macOS and Linux support the four utilization checks below. Linux also supports load average. The server evaluates Device offline.

**CPU utilization**

Percentage of CPU time spent busy across processors between samples. Linux treats I/O wait as idle.

**Memory utilization**

Physical memory in use. Windows uses available physical memory, Linux uses MemAvailable, and macOS estimates available memory from free and inactive pages.

**Disk space used**

Percentage of the system volume unavailable to the agent. This is the Windows system drive, the macOS data volume or the Linux root filesystem.

**Network utilization**

Highest percentage of link speed used in either direction across active interfaces with a known speed. Loopback and tunnel interfaces are excluded.

CPU and network checks need two readings to establish a rate. A disconnected interface or unknown link speed does not count as zero usage.

### Linux load average

Choose **Performance** and **Linux load average**. Linux counts tasks running, waiting for CPU time or in uninterruptible sleep, often while waiting for disk I/O. A server can have high load even when CPU utilization is low.

**Load average window (minutes)** selects the 1, 5 or 15 minute average from `/proc/loadavg`. The default is 5. Each check samples the current Linux average. The alert timer starts when the sampled value reaches a threshold.

**Normalize by CPU count** is on by default. The agent divides load by the number of online logical CPUs and multiplies by 100. On a four-CPU host, a load of 6 is 150%. Use this mode for a profile shared by servers of different sizes.

**Warning threshold**

- **Normalized default** 100%
- **Raw default** 1

**Critical threshold**

- **Normalized default** 150%
- **Raw default** 1.5

**Recovery threshold**

- **Normalized default** 80%
- **Raw default** 0.8

Turning normalization off divides the thresholds by 100. Adjust them for the host. For equivalent thresholds on a four-CPU host, use 4, 6 and 3.2. Choose **Alerts and history** to graph the selected average in the same units as the thresholds.

## Log monitoring

Under **Devices > Configure Monitoring > Add check**, select **Log monitoring**. Choose the source, occurrence count, time window and severity. Assign the check from **Devices > Configure Monitoring** or through an enabled profile. The agent evaluates the check locally. Alerts include a source label, threshold and time window. Raw log entries stay on the device.

A count of 10 and a window of 5 minutes triggers when the agent observes at least 10 matching entries in the last five minutes. Several matches within one entry count once. Set the check interval shorter than the window. Use a failure duration of zero for the first qualifying sample, or a longer duration to require sustained activity. Recovery starts when the count falls below the threshold. An unreadable source interrupts timing and leaves an existing alert open. Check the agent log for collection errors.

### Log file pattern

Use an absolute local path to a UTF-8 or ASCII text file. Choose a profile that targets devices with that path. The agent follows new lines from the end of the file on its first successful sample. Saving a new check revision starts a fresh position. The agent saves its position and recent counts locally so a restart can resume the check.

- Use a fixed path such as `/var/log/nginx/access.log` for a file that gets renamed or truncated during rotation.
- For daily IIS logs, use a path such as `C:\inetpub\logs\LogFiles\W3SVC1\u_ex*.log`. Wildcards apply to the file name. The agent follows the last file name in ordinal sort order. Use names whose dates sort chronologically. Only one file is followed at a time.
- The agent counts completed lines when it reads them. It does not parse timestamps inside a file. A line split between samples counts when its newline arrives. Lines longer than 64 KiB are skipped. Each sample reads up to 16 MiB. Sustained traffic above this rate can delay detection. Files rotated away while the agent is stopped can leave gaps.
- To alert when a log disappears, also assign a **File missing** check to its fixed path.

### Web server examples

Select **Regular expression** for these examples. Check your actual log format and adjust the count to normal traffic levels. Each example counts across the device's selected log, without grouping by client IP.

**HTTP 401 or 403 in a combined access log with a quoted request**

- **Pattern** `"\s+40[13]\s`
- **Example threshold** 20 in 5 minutes

**IIS failures when the final fields are status, substatus, Windows status and elapsed time**

- **Pattern** `\s40[13]\s\d+\s\d+\s\d+\s*$`
- **Example threshold** 20 in 5 minutes

**Repeated WordPress login requests**

- **Pattern** `(?i)\s/wp-login\.php[?\s]`
- **Example threshold** 10 in 5 minutes

These patterns flag activity for review. Requests may be legitimate. Check the original web server logs before responding.

### Windows Event Log

Enter the channel name and numeric event ID. For example, use **System** and **7036** to count matching service state events. The agent queries the channel for the time window on every sample. An event seen on successive samples contributes only once to each window. The first sample includes recent events from before the assignment. The agent service account needs read access to the channel.

### System journal pattern

On Linux the agent checks the systemd journal MESSAGE field. For example, enter `Failed password` as a literal pattern. Matching is case-sensitive. For case-insensitive regular expressions use `(?i)` at the beginning. The first sample reads the selected time window. Subsequent samples resume after the last journal cursor and expire earlier matches using journal timestamps. The agent rebuilds the window after a restart. The device needs journalctl with JSON output field selection and access to the journal. Entries whose MESSAGE field is omitted by journalctl cannot match.

## Security checks

Select **Security** in **Devices > Configure Monitoring > Add check** and assign the check from **Devices > Configure Monitoring** or through an enabled profile. Set a severity, check interval, failure duration and healthy duration. New security checks default to 60 seconds between samples, or 300 seconds for configuration snapshots. A duration of zero acts on the first qualifying sample. If a data source cannot be read, the agent logs the failure and interrupts the timer. An open alert stays open until the agent can verify recovery.

### Change detection

**Service changes**

- **Windows** Service name, image, service DLL, account, type and startup configuration
- **Linux** systemd service units, enabled state, unit files and drop-ins

**Startup program changes**

- **Windows** Run and RunOnce entries for the machine and loaded user hives, common and local profile Startup folders
- **Linux** Enabled system services, rc.local, global XDG autostart files and profile scripts

**Scheduled task changes**

- **Windows** Task Scheduler definition files, including program and trigger where available
- **Linux** systemd timers, system crontab, cron directories and user cron spool

**Local account changes**

- **Windows** Local user name, SID and enabled state
- **Linux** Local passwd entries including UID, GID, home and shell

**SSH authorized key changes**

- **Windows** —
- **Linux** authorized_keys in local account home directories

**Sudoers changes**

- **Windows** —
- **Linux** /etc/sudoers and files under /etc/sudoers.d

**Hosts file changes**

- **Windows** Windows hosts file
- **Linux** /etc/hosts

**Microsoft Defender protection disabled**

- **Windows** Antivirus or real-time protection disabled
- **Linux** —

Choose **Detect additions**, **Detect modifications** or **Detect removals**. Use **Exclude names (regular expression)** to omit matching names or paths. Checks that read configuration files compare fingerprints. An edited cron file, for example, counts as a modification. A change that occurs and reverts between samples may not be observed. The initial sample establishes the local baseline. Changing the exclusion expression changes the baseline scope.

Review the affected items on the device before accepting. Alert details show a bounded summary. A single approval covers the entire reported snapshot, including items outside the displayed summary. Command arguments, private key contents and script bodies are excluded. The Windows account and Defender checks require the corresponding PowerShell modules. Linux checks use local files and systemd, not directory accounts or remote home inventories.

### Security detection library

Choose **Windows security event**, **Linux security journal** or **Web server security log**. Select a **Detection preset** or enter an original rule. The preset fills in editable check settings. Saving or deleting a preset does not change previously assigned checks.

- **Windows security event** uses an event log channel and event ID. **Event data field** selects a named XML data value. **Field regular expression** filters that value. Leave both empty to count all matching IDs. Presets include audit changes, remote login failures, Defender events and PowerShell script blocks. The relevant audit or script block logging must already be enabled. The RDP preset selects remote interactive failures and may miss network-level authentication failures.
- **Linux security journal** reads journal messages. **Journal identifier** restricts the source, for example sshd. Choose a suitable identifier for the distribution. SSH, sudo, account creation and SELinux rules depend on what the journal receives.
- **Web server security log** reads new entries from the **File path**. Choose a **Log format** matching the actual server. Apache / NGINX combined uses a standard access log. IIS W3C expects the default 15 fields including the client IP, user agent and referer. Use Raw line for custom layouts. **Match field** selects the decoded request path and query, HTTP status or user agent. Adjust the file path before deploying. These patterns flag potential probes and do not confirm compromise.

**Group matches by** selects all matches, source IP or username. The threshold applies separately to each group. The alert reports the largest matching group, its count and the first and last times. For text rules on journal messages or raw lines, capture the selected value with a named group such as `(?<ip>[0-9a-fA-F.:]+)` or `(?<user>\S+)`. **Excluded IPs or usernames (comma separated)** accepts exact values. Review client IP logging behind proxies. Mark **Authentication failure** to include a detector in the corresponding dashboard card.

Use **Test detection** with a sanitized sample log line or **Event data fields (JSON)** such as `{"LogonType":"10","IpAddress":"192.0.2.1"}`. The test checks the match and grouping key. It does not query a device or simulate the time window. Avoid entering sensitive log content. Patterns use bounded .NET regular expressions without backtracking.

Open **Detection library** and enter a unique **Name**. **Save as new preset** makes a shared copy. **Delete preset** removes a custom entry. **Export JSON** and **Import JSON** transfer a versioned definition of the same check type. Import loads a draft. Save the check or a new preset to retain it.

### Local group membership changed

Choose the local group name on the target system. Use separate checks and platform filters for groups with different names. Select **Members added**, **Members removed**, or both.

**Windows**

- **Example** Administrators
- **Membership checked** Direct local group entries with account names and SIDs

**macOS**

- **Example** admin
- **Membership checked** Directory Service member names, member identifiers and nested group identifiers

**Linux**

- **Example** sudo or wheel
- **Membership checked** Local supplemental members and users with the matching primary group ID

The check compares direct entries with the approved membership. It does not expand nested groups. The alert can contain member names and identifiers, including in notification emails. Review the full membership on the device if a change involves many accounts.

### Failed login attempts

Set the count and time window. For example, a count of 10 and a window of 5 minutes triggers when a sample finds at least 10 matching failure events in the preceding 5 minutes. Set the interval shorter than the window. Counts span all accounts on that device. The agent sends the threshold and window with the alert and keeps raw log messages local.

- Windows checks the Security log for event 4625. Failure auditing must be enabled and the agent must be able to read the log.
- Linux checks the system journal for OpenSSH and selected local login failures. The journal must contain the authentication events.
- macOS checks the unified log for selected authentication failures from SSH, loginwindow and Directory Services.

Counts depend on the messages recorded by the operating system. A single attempt can produce several events. Test a known failure on each target platform before choosing a threshold.

### Firewall disabled and firewall rules changed

**Firewall disabled** reports when a supported firewall is inactive. **Firewall rules changed** compares snapshots of the configuration. Choose both to check availability and rule changes independently.

**Windows**

- **Availability** Any active Domain, Private or Public firewall profile is disabled
- **Changes** Profile defaults and Windows Firewall rule settings, including action, direction, applications, addresses and ports

**macOS**

- **Availability** Application Firewall global state
- **Changes** Application list, block-all, signed application and stealth settings

**Linux**

- **Availability** firewalld service state, UFW status or presence of an nftables input hook
- **Changes** Runtime firewalld zones and available policies, verbose UFW status or the stateless nftables ruleset

Linux uses the first installed backend in the order firewalld, UFW, nftables. Verify that the detected backend manages the device. An active service or input hook alone cannot confirm that traffic is filtered as intended. Firewall alerts contain a fingerprint of the change. Inspect the rules locally to identify the differences.

### Review a change

The first successful snapshot, group or firewall reading establishes a local baseline. Restarts preserve it. A change can recover when the original state returns. To approve an intentional change, verify it on the device and open the matching active alert. Choose **Accept changes**. This requires Monitoring Edit and records the administrator in the timeline. The agent receives the approved fingerprint on its next check-in. A subsequent change needs a separate review.

## Services and processes

For **Service stopped**, use the Windows service name, the Linux systemd unit name or the macOS system launch daemon label. Examples include `Spooler`, `sshd.service` and `com.apple.syslogd`. Choose services expected to stay running. A missing service also triggers the check.

For **Process missing**, enter the process name without a directory. The Windows .exe suffix is optional. One running instance satisfies the check.

## File checks

Use an absolute local file path. **File missing** checks for the presence of the file. **File changed** saves a SHA-256 baseline on the device at the first successful read and compares subsequent reads with it. Changing the timing or severity preserves the baseline. A different path has its own baseline. A missing file also raises an alert. Choose a longer interval for large files because the agent reads the file at each check.

Open the alert to review the reported SHA-256 hash. After verifying an intentional change, select **Accept changes**. The server records who approved the hash. Only that device and check receive the approved hash at the next check-in. The alert clears after the file matches for the healthy duration. A different hash needs separate review.

## Custom scripts

1. Create a script action with **Purpose** set to **Monitoring**.
2. Under **Custom**, choose **Script** and select an action for each applicable platform. Windows accepts Windows PowerShell, PowerShell 7 and Batch. Linux and macOS accept Bash or Zsh. The interpreter must be installed on the endpoint.
3. Choose the check interval, timeout, consecutive failures and consecutive successes. The default interval is 900 seconds and the minimum is 60. The timeout defaults to 60 seconds and cannot exceed 300 seconds or the check interval.
4. Assign the check through a profile. Configuring a script check or targeting it requires Monitoring View, Monitoring Edit and Deploy actions permissions. Platforms with no selected script skip this check.

**Exit code 0**

Success

**Exit code 1**

Warning

**Exit code 2**

Critical

**Exit code 3**

Unknown

**Exit code Other**

Execution error

Unknown results, timeouts and execution errors count as failures at the configured error severity. The default is Warning. Two consecutive failures open an alert by default. Two consecutive successes clear it. An open critical alert keeps its severity until recovery.

The agent downloads its assigned script over the authenticated connection and reuses it for that check revision until restart. Each check finishes or times out before it runs again. Only alert transitions are reported. Script checks do not create policy history. The first 512 characters of standard output can appear in the alert timeline and email. Avoid sensitive data.

## Device offline

Under **Availability**, select **Device offline**. Assign it to an enabled monitoring profile for devices expected to stay online. Only devices assigned this check can trigger a Device offline alert on the overview. The server uses the existing agent connection heartbeat and recent check-ins. It does not ping devices or require an extra agent request.

The default severity is Critical. The **Offline duration (seconds)** defaults to 300. The absence timer starts when the server first observes no current connection or recent check-in, allowing 90 seconds for presence to expire. A server restart restarts the absence timer for devices without an open alert. Set a healthy duration if a device must stay online before the alert clears. An open alert remains visible under **Active Alerts**.

## Timing and reporting

Utilization checks use percentages. Linux load average has separate defaults above. For example, a disk warning at 90% used corresponds to 10% free space. Other checks use **Alerts only**. Scripts choose severity through exit codes. Log, security, service, process, file and offline checks use the configured severity.

**Check interval (seconds)**

- **Purpose** Time between local measurements, from 10 to 3600 seconds
- **Default** 30

**Reporting**

- **Purpose** **Alerts only** omits scheduled history. **Alerts and history** includes periodic summaries.
- **Default** Alerts only

**History reporting interval (minutes)**

- **Purpose** Time between summaries sent to the server, from 1 to 1440 minutes and at least as long as the check interval
- **Default** 5

**Warning threshold (%)**

- **Purpose** Lower alert threshold
- **Default** 85

**Critical threshold (%)**

- **Purpose** Higher alert threshold
- **Default** 95

**Time above threshold (seconds)**

- **Purpose** How long readings must stay at or above the warning or critical threshold
- **Default** 300

**Recovery threshold (%)**

- **Purpose** Utilization must fall to this level or lower to recover
- **Default** 75

**Time below recovery threshold (seconds)**

- **Purpose** How long readings must stay at or below the recovery threshold to clear the alert
- **Default** 120

Under **Collection**, set how often the agent measures usage and sends history. Under **Alert Conditions** and **Recovery Conditions**, set the thresholds and timers. The agent evaluates each reading and sends alert changes without waiting for a history report.

For performance checks, choose recovery below warning and warning below critical. An alert can escalate from warning to critical. It retains the highest severity until the recovery condition is sustained. An unavailable sample interrupts timing without clearing an active alert. Both durations accept 0 to 86400 seconds. Zero requests immediate evaluation at the next sample.

Select **Create** to save the new check. Open its name to make changes and select **Save**. Changes apply to every profile using the check. **Cancel** discards edits. Remove a check from all profiles before deleting it.

## Delivery and retention

At check-in, the agent receives its assigned performance, security, service, process, file, script and log checks. The agent evaluates samples locally. **Alerts only** sends a report when a warning or critical condition starts, escalates or recovers. **Alerts and history** also sends minimum, average, maximum and sample count at the first sample on or after the reporting interval. Checks due together share readings.

An agent can queue up to 512 unsent reports in memory. During an outage it retries automatically and gives alert changes priority over summaries. Restarting the agent discards unsent reports and partial summaries. The server retains readings for 30 days and keeps open alert levels separately. Alert changes are recorded on the server. This collection step does not send notification emails.

## Assignments and permissions

In **Monitoring Profiles**, choose the platforms, checks, device groups and devices. Leave **Enabled** off while preparing a profile. Monitoring View allows inspection of checks and assignments. Monitoring Edit also allows changes when combined with View.
