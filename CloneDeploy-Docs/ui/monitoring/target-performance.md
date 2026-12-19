# Network target performance

Select **Performance** on a [network target](targets.md) to view response times in milliseconds and SNMP readings in their configured units. Select a range from one hour to 30 days. Each check with recorded samples has its own chart.

To collect data, enable **Record response time history** on the network check. Only successful response times contribute latency samples. For [SNMP value](monitors.md) checks, enable **Record value history**. All valid readings appear, including values that triggered alerts. Missing readings are omitted. Gaps can indicate failed checks or periods when polling paused.
