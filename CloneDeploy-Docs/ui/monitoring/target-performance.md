# Network target performance

Select **Performance** on a [network target](targets.md) to view response times in milliseconds and SNMP readings in their configured units. Select a range from one hour to 30 days. Each check with recorded samples has its own chart.

When an interface has **Monitor bandwidth** enabled, select [Device](target-performance-device.md) for check history or [Bandwidth](target-bandwidth.md) for interface traffic.

For [services](services.md#performance-history), the **Performance** tab appears only when history is enabled. Ping and internet connectivity show latency and packet loss. HTTP / HTTPS and DNS show response time. NTP shows signed clock offset in milliseconds, including readings outside the configured limit.

For network devices, enable **Record response time history** on the network check. Only successful response times contribute latency samples. For [SNMP value](monitors.md) checks, enable **Record value history**. All valid readings appear, including values that triggered alerts. Missing readings are omitted. Gaps can indicate failed checks or periods when polling paused.

For [Internet connectivity](services.md#internet-connectivity), enable **Record latency and packet loss history**. Response time is the average time for successful pings as measured by the source, including hostname resolution. Packet loss is the percentage of unanswered pings across all destinations. If every ping times out, the packet loss chart shows 100% and response time has a gap. Checks with no usable probe results leave both charts empty for that interval.
