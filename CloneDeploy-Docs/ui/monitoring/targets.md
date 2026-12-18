# Network Targets

Open **Monitoring > Network Targets** to check a host or service from the CloneDeploy server or a designated agent. The target itself does not need an agent. For example, check a branch router from a server at that branch.

## Set up a target

1. In [Monitors](monitors.md), create a **Network** monitor. Choose the check, sample interval, timeout, severity and failure and recovery durations.
2. In [Monitoring Profiles](profiles.md), create a **Network monitoring profile**, add the network monitors and enable the profile.
3. To check from a Windows, macOS or Linux agent, open the device's [Monitoring tab](../devices/device-details-monitoring.md) and enable **Allow this device to act as a monitoring probe**. Choose an always-on device that can reach the target. Skip this step for server checks.
4. Select **New Network Target**. Select **Device type** to classify a switch, router, firewall, access point, UPS, printer, generic SNMP device or generic host. This selection is for identification. Enter a unique **Name**, optional **Description** and one **IP address or hostname**. Enter the host alone, without a scheme, port, path or credentials. Loopback, link-local and multicast destinations are blocked.
5. Choose the **Monitoring source** and one or more network profiles. Select **Enabled** and **Create**. Both the target and a matching profile must be enabled for checks to run.

Open a target to inspect individual results and the last check time in UTC. See [Overview](target-overview.md), [Performance](target-performance.md), [Active Alerts](target-alerts.md) and [Dependencies](target-dependencies.md). Choose **Edit** to change settings. Use **Save** to apply changes or **Cancel** to discard edits. Disable the target to pause checks. Deleting a target removes its check state and response time samples. Reassign or remove all targets using a probe before turning off that probe.

## Choose a check

| Check | Success condition |
|---|---|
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
