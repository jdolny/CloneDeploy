# Network device and service checks

Open **Monitoring > Network Devices** or **Monitoring > Services**, select a name and choose **Checks**. Select **Refresh** for updated results or **Edit** to change the configuration.

For network devices, each row shows a check, its assignment source, interval, latest result, latency and schedule. The source can be a profile, a direct assignment or automatic ping or SNMP collection. A hardware threshold uses the most recent successful SNMP system reading. A dash means the reading or time is unavailable.

For services, **Check settings** shows the source, last result, interval and timeout. **Alert settings** shows the severity, delays and thresholds. Internet connectivity checks list the individual destinations, replies, latency and packet loss.

## TLS certificate expiry

**Days remaining** is measured at the last check. A value of zero means fewer than 24 hours remain. Negative values indicate an expired certificate. **Certificate subject** identifies the presented leaf certificate and **Expires** shows its expiration date and time. The subject can include a wildcard or several distinguished name fields. An empty subject falls back to the certificate’s DNS name when available.

Review the check status alongside the dates. An invalid certificate can still have time remaining. A validation failure remains a failed check even when the certificate details are available.

## Service identity and time

TLS checks show the issuer, hostname match and SHA-256 fingerprint when a certificate is available. SSH checks show the host key fingerprint. When change alerts are enabled, compare the baseline and current fingerprints. After verifying a planned change, select **Accept fingerprint** with Monitoring Edit permission. A fresh check and the configured healthy duration determine recovery. An invalid TLS certificate still fails validation.

For NTP, a positive clock offset means the remote clock is ahead of the monitoring source. Compare readings from multiple servers if the source's own clock may be wrong.

## DNS results

For [DNS resolution](services.md#dns-resolution), review the record type, resolver and **Resolved values**. When the answer set changes, compare it with **Baseline**. If you have Monitoring Edit permission and the change is intentional, select **Accept baseline**. Refresh the page if the check has run again since you opened it.
