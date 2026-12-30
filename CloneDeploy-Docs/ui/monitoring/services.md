# Services

Open **Monitoring > Services** for standalone availability checks from the CloneDeploy server or a designated agent. Each service has its own check, timing and severity. Use **Description** to record the service owner or purpose.

<div class="ui-controls-spacer"></div>

Select a health status above the list to filter it. Select the same status again to clear the filter. You can combine a status with a search. The count beside the search shows matches out of the total, and **Last updated** shows when the list refreshed.

## Service details

Select a service name to open its **Overview**. The header shows the service name and status. Use the back arrow to return to Services. Choose **Edit** in the upper right to change a service. The adjacent menu includes **Refresh** and **Duplicate Service**. With view-only access, select **Refresh** directly.

Use the tabs on the left, or across the top on a small screen, to switch sections.

- **Overview** shows the latest readings and the last and next scheduled check times in local time. Select **Refresh** to update the times.
- **Checks** shows detailed results. **Check settings** shows where and how often the check runs. Under **Alert settings**, **Immediately** means the first failed check opens an alert or the first healthy check resolves it, depending on which delay is set to zero.
- **Performance** appears when the service records history.
- **Alerts** contains **Active alerts** and **Alert History**.
- **Dependencies** shows the upstream and downstream paths.

## Ping a host

1. Select **New Service**, enter a **Name** and set **IP address or hostname** to google.com.
2. Leave **Check type** set to **Ping** and choose the **Monitoring source** that should send the request.
3. Review **Check interval (seconds)**, **Timeout (seconds)**, **Severity**, **Alert after failing for (seconds)** and **Resolve after healthy for (seconds)**. For example, use 60 seconds for the interval and 180 seconds for the failure duration.
4. Leave **Enabled** on and select **Create**. Select the service to see recent results, performance and alerts.

## Internet connectivity

1. Select **New Service**, enter a name and select **Internet connectivity** as the **Check type**.
2. Choose the server or an agent probe as the **Monitoring source**. Enter two to four distinct IP addresses or hostnames under **Test destinations**. Use **Add destination** or the delete button to change the list. Choose destinations on independent networks that respond to ICMP echo requests from that source.
3. Set **Minimum successful destinations**. With a minimum of two and three destinations, the check passes when any two respond.
4. Set **Timeout (seconds)** per ping, from 1 to 10 seconds. The **Check interval (seconds)** must allow at least three timeouts. The defaults are a 2-second timeout and a 60-second interval.
5. Enable **Record latency and packet loss history** to keep charts. Set **Alert after failing for (seconds)** and **Resolve after healthy for (seconds)** for alerting, then choose **Create**.

Each check sends three pings per destination. Destinations run in parallel and a single reply marks that destination successful. The service opens one alert if the number of successful destinations stays below the minimum for the failure duration. If a probe is unavailable and the missing results could change the outcome, the status is unknown.

The **Checks** tab shows each destination’s status, replies, response time and packet loss. Name resolution failures count as destination failures. Unsent pings do not count as lost packets. Use **HTTP / HTTPS** to test a website that blocks ICMP.

## DNS resolution

1. Choose **New Service**, enter a name and select **DNS resolution**. Enter the query name in **IP address or hostname**. For a PTR lookup, enter the IP address to reverse.
2. Select **Monitoring source** and **Record type**. Leave **DNS server** blank to use the source’s configured resolvers, or enter the IP address of one resolver to test. The check uses DNS port 53. Create separate services to compare two DNS servers.
3. Optionally enter an **Expected value** and select **Exact** or **Contains** under **Match**. A match in any one returned record is sufficient. Leave the field blank to accept any nonempty set of records of the requested type.
4. Optionally enable **Alert on record changes**. Configure severity, failure duration and healthy duration. Select **Create**.
5. Open **Checks** to inspect **Resolved values**. Enable **Record response time history** for a latency chart.

**A**

- **Example query** web.example.org
- **Example returned value** 192.0.2.10

**AAAA**

- **Example query** web.example.org
- **Example returned value** 2001:db8::10

**CNAME**

- **Example query** alias.example.org
- **Example returned value** web.example.org

**MX**

- **Example query** example.org
- **Example returned value** 10 mail.example.org

**TXT**

- **Example query** example.org
- **Example returned value** v=spf1 -all

**NS**

- **Example query** example.org
- **Example returned value** ns1.example.org

**SRV**

- **Example query** _ldap._tcp.example.org
- **Example returned value** 0 100 389 dc.example.org

**PTR**

- **Example query** 192.0.2.10
- **Example returned value** web.example.org

**Exact** compares the full formatted record, including the preference for MX or the priority, weight and port for SRV. **Contains** can match just the host portion. DNS names ignore capitalization and trailing dots in exact comparisons. TXT matching preserves case. An empty response, timeout or failed query fails the check. A missing probe result gives an unknown status.

With change detection enabled, the first successful set of answers becomes the **Baseline**. A different set must persist for the configured failure duration to open an alert. Order, duplicates and TTL changes do not count. After verifying an intentional change, select **Accept baseline** under **Checks**. The server checks the record again and applies the healthy duration before clearing an alert. If the answer fails the expected value check, correct the DNS record or edit the expected value first. Changing the check definition resets the baseline.

## Performance history

The **Performance** tab appears when you enable history for a supported service. Turning off history stops recording chart samples. Current results, alert evaluation and alert history continue.

**Ping and Internet connectivity**

- **Setting** **Record latency and packet loss history**
- **Charts** Latency in milliseconds and packet loss as a percentage

**HTTP / HTTPS and DNS**

- **Setting** **Record response time history**
- **Charts** Request or lookup time in milliseconds

**NTP**

- **Setting** **Record clock offset history**
- **Charts** Signed clock offset in milliseconds. Positive values mean the remote clock is ahead of the monitoring source.

Other service types, including TLS certificate expiry and TCP port, show current results on **Overview** and incidents under **Alerts**. They do not collect performance history.

## Response time and packet loss

Set **Maximum response time (ms)** on ping, TCP, HTTP, DNS or internet checks. Leave it blank to skip the threshold. A response at the limit passes. Response time includes name resolution and any required response checks. The timeout still ends the request.

For ping, a single request contributes either 0% or 100% loss. The chart averages those measurements over each time interval. Setting **Maximum packet loss (%)** switches from one request to three per check. Set the timeout to at most 10 seconds and allow at least three timeouts per interval. A limit of zero requires all three replies. For internet connectivity the limits apply to average latency of successful replies and total packet loss across destinations. The minimum destination count must also pass. Enable **Record latency and packet loss history** to chart both readings.

## Protocol checks

Choose the monitoring source that has network access to the service. Administrators can select a **Managed credential** of type Username / Password. Use a dedicated account with only the access the check needs. The selected probe receives the credential when running the check. Assign credentials only to trusted probes.

**NTP**

- **What to configure** UDP 123, **Maximum clock offset (ms)**
- **What passes** A synchronized time server responds and the absolute difference from the monitoring source's clock is within the limit. Overview shows the signed offset and stratum.

**LDAP / LDAPS**

- **What to configure** LDAP on 389 or LDAPS on 636
- **What passes** A successful LDAP v3 bind. Leave the credential blank for anonymous bind. For authenticated bind, enable LDAPS and use a bind DN or a username the directory accepts.

**SMTP / SMTPS**

- **What to configure** SMTP on 25 or implicit TLS on 465
- **What passes** The server greets the client and accepts EHLO and NOOP. The check sends no mail. STARTTLS is unsupported.

**SMB share**

- **What to configure** Host address and **Share name**, for example Files, plus a managed credential
- **What passes** The account can log in over TCP 445 and connect to the share using SMB2 or later. No file is written. Use DOMAIN\user for a domain account.

**SSH**

- **What to configure** TCP 22
- **What passes** The host presents a key during SSH negotiation. The check ends before user authentication.

**DHCP**

- **What to configure** IPv4 server on UDP 67
- **What passes** The server answers a unicast DHCPINFORM with a matching ACK. This checks the source's existing subnet without allocating a lease. The source must have permission and exclusive access to UDP 68. If the port is busy, the reading is unavailable.

**RADIUS**

- **What to configure** UDP 1812, managed credential with shared secret in the password field
- **What passes** The server responds to Status-Server with a valid authenticator. Enable Status-Server and register the monitoring source as a RADIUS client. The username is unused.

**UDP echo**

- **What to configure** UDP 7 or the configured echo port
- **What passes** An echo service returns the same random payload. Use the corresponding protocol check for other UDP services.

## HTTP and JSON

For a JSON API, select HTTP / HTTPS and specify **JSON field path** and **Expected JSON value**. For example, use `checks.0.status` and `ok` for a response containing `{"checks":[{"status":"ok"}]}`. Names and values are case-sensitive. Use zero-based array indexes and enter string values without quotes. The entire JSON response must fit in 64 KiB. When a text condition is also set, both must pass.

Enter **Public request headers** one per line, for example `Accept: application/json`. Supported names are Accept, Accept-Language, User-Agent and X- headers. These settings are visible to monitoring viewers. Keep secrets out of headers and URLs. For HTTPS services, select **HTTPS authentication** and choose Basic or Bearer token. Store the token in the managed credential's password field. Bearer authentication ignores the username.

**Follow same-origin redirects** follows up to five redirects within the original scheme, host and port. Leave this off to check the first status code.

## Other checks

- For HTTP or HTTPS, enter a **Host or URL**. A complete URL supplies the scheme, port and request path. When entering a hostname, set **HTTPS**, **Port** and **Request path** separately. Set **Expected HTTP status** to the exact code you expect. Optionally enter a phrase in **Response contains (case-sensitive)**.
- For TCP, enter the port to test. Optionally set **TCP banner contains** to require a case-sensitive match in the first 4 KiB the server sends. The check sends no application data.
- Enable **Alert on host key changes** for SSH or **Alert on certificate replacement** for TLS to compare SHA-256 fingerprints against the first healthy reading. Verify a new fingerprint independently before selecting **Accept fingerprint** under **Checks**. Changing the check settings resets the baseline.
- For **TLS certificate expiry**, specify the port and the number of remaining days that triggers an alert. **Days remaining** shows the number of whole days at the last check. Open the service’s **Checks** to see **Certificate subject** and **Expires**. When available, these values also appear in alert and recovery details. A certificate can appear here even if TLS validation failed. A failed connection without a certificate leaves these fields blank.

The **Actions** column stays pinned to the right as you scroll. Hover over an icon or focus it with the keyboard to see its label. Select **Duplicate Service** to copy the settings, enter a new name and select **Create**. Edit either service independently. Use **Edit** and **Save** to change a service or **Cancel** to discard changes. To remove a service, select **Delete Service** and confirm.
