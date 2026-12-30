# Threat advisories

Open **Security > Threat intelligence > Threat advisories** to monitor new CVEs and active exploitation, even before a device match is available. To identify affected devices and track remediation, open **Security > Vulnerabilities**.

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
