# Threat advisories

Open **Security > Threat intelligence > Threat advisories** to monitor new CVEs and active exploitation, even before a device match is available. To identify affected devices and track remediation, open [Security > Vulnerabilities](../reports/vulnerabilities.md).

## Emerging threats

Open **Security > Threat intelligence > Emerging threats** to see announcements even before a CVE or patch is available. Select a headline to see **Related coverage**, the source links, watchlist terms and any CVEs identified in the feeds. **Matching devices** comes from confirmed, active CVE matches in the latest inventory assessment. A headline alone cannot establish exposure.

Articles can be grouped by a shared CVE, distinctive name or similar headlines. These are automated estimates. Verify claims with the publisher. Priority points reflect wording about active exploitation (40), zero-days, possible named threats, unpatched issues or emergency updates (35 each), ransomware, multiple publishers or a watchlist match (25 each), and critical issues or remote code execution (15 each). Recent stories with news signals receive 10 extra points for the first 24 hours. Emerging starts at 35 points and Major at 65. Scores can change over time.

Select **Close** to leave the announcement unchanged. Administrators can **Acknowledge for everyone** to hide the whole story from the open list, dashboard and upcoming digests. Later coverage grouped with the story stays acknowledged. Filter by **Acknowledged** and select **Reopen** to reverse this. CVEs have separate acknowledgements. Add **Emerging threats** in the dashboard editor for up to five open announcements from the last seven days.

## Security news

This tab shows individual articles, newest first. **Status** defaults to **Open**. Choose **Acknowledged** to review stories already acknowledged or **All** to see both statuses.

**Priority** defaults to **Major and Emerging**. Choose **All** to include routine news, or select **Major**, **Emerging** or **News** to see only articles with that label. You can combine priority with search, status and watchlist filters.

On any **Threat intelligence** tab, administrators can select the arrow next to **Watchlist** and choose **News feed settings**. The settings apply to **Security news** and **Emerging threats**. Choose publishers and set **Retention in days** from 7 to 90 (default 30). Select **Save settings** to apply changes or **Cancel** to discard them.

Review publisher terms before enabling optional sources. The server reads feed entries only and stores short plain-text excerpts. Disabling a source hides its articles and the next collection removes them.

**Update security news** runs hourly in Task Scheduler and can be disabled independently. Failed feeds keep recent articles until they age out. Review task history and each feed's last successful check.

Administrators can select **Major security news in daily and weekly digests** under **Email Notifications > Digests** and enable daily or weekly delivery. This option is off by default and works independently of threat intelligence and urgent alerts. Only open stories that first reached major priority during the digest window qualify.

## Review the signals

By default, **Threat advisories** shows open threats that are urgent, involve watched products or match managed devices. Select **Include unrelated vulnerabilities** to broaden the list while keeping your other filters. Select **Identified products only** to hide rows marked **Product unavailable**. A missing product name means the advisory data has no usable product mapping. It does not rule out exposure.

Enter a complete CVE ID to search all tracked advisories, including acknowledged items and those without product names. Clear the ID to resume your previous filters. Partial IDs and keyword searches use the current filters.

**7 days or urgent** includes the last seven UTC calendar days at any priority plus older urgent items. Choosing **Last 7 days** and setting **Threat priority** to **Urgent** requires both conditions. Select **Reset filters** to restore the default view, including open status, all priorities and no signal or search filter.

Hover over a **Threat priority** badge or select a CVE to see why CloneDeploy assigned its priority. **Critical severity** describes the CVSS score, so a critical CVE can have a lower threat priority in your environment.

Select a signal to filter, or select it again to clear. Use **All tracked** for older entries. Search by CVE, vendor, product or description. Select a CVE to open the details dialog. Scroll through the advisory, **Daily EPSS** history, remediation when available, **Matching devices** and source links. The actions stay at the bottom. Select **Close** or press Escape to return to the list without changing the threat.

- **Newly listed as exploited** counts vulnerabilities CISA added to its Known Exploited Vulnerabilities (KEV) catalog during the selected period. Exploitation may have started earlier.
- **Critical severity** uses the publication date and a CVSS score of at least 9. The [NVD modified feed](https://nvd.nist.gov/vuln/data-feeds) covers approximately eight days of changes. The server builds up to 30 days of recent activity as updates run. The initial import and long outages can leave gaps.
- **Rising EPSS** requires an increase of at least ten percentage points on consecutive UTC collection days. The chart builds from daily samples for up to 30 days. [FIRST EPSS](https://www.first.org/epss/) estimates exploitation probability over the next 30 days.
- **Ransomware use** means [CISA](https://github.com/cisagov/kev-data) has associated the CVE with a ransomware campaign. This alone does not establish an ongoing outbreak.
- **Watched** includes manually followed vendors and products as well as products identified from assessed inventory. Names and identifiers can differ between feeds.
- **Device matches** come from high-confidence detections after manual exclusions. A zero count can also mean missing or stale inventory, incomplete mappings or unassessed equipment.

CloneDeploy assigns **Urgent** to KEV entries with confirmed device matches or recent KEV or ransomware activity on a manual watch. **High** covers other KEV entries and critical CVEs on watched or matched products. Other critical CVEs, recent EPSS rises and EPSS of 50% or more are **Elevated**. Remaining items are **Informational**. These are local prioritization rules. Review vendor guidance before acting.

**Acknowledge for everyone** removes an item from the open queue, dashboard and threat emails. Find it under **Acknowledged** and select **Reopen** to reverse this. This shared decision does not change software vulnerability counts, remediation or manual exclusions.
