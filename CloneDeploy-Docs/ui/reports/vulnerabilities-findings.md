# Detected vulnerabilities

Select **High** in the Confidence column to review the installed version and the matching exact version or range. See **Potential vulnerabilities** for low-confidence matches.

Select **Critical**, **High** or **Known exploited** to narrow the results. Select the same card again to clear it. The cards count unique CVEs for the selected **Status**. Choose **Active**, **Manually excluded** or **All** to review current matches.

Search by CVE, software, KB or device. Expand a product under **By software** or switch to **List by CVE**. Select a CVE to open its Microsoft advisory for Windows and .NET Framework patches or its NVD record for other software.

Select a device count to open a dialog for that CVE and software version. The **Device** and **Last inventory (UTC)** columns show which devices matched and when they last reported inventory. Select a device name to open its **Vulnerabilities** tab. Select **Close** or press Escape to return to your results.

## Manual exclusions

The **Manual exclusions** tab lists unexpired device exclusions, including versions no longer installed. Filter by device, CVE or software to review the reason, notes and creator. With Device Edit permission, open the three-dot menu and select **Restore** to remove an exclusion. [Device vulnerabilities](../devices/device-inventory-vulnerabilities.md) explains how to exclude a CVE. Exclusions affect active counts and email digests. Software coverage and patch diagnostics retain the original evidence.

## Windows and .NET Framework patch checks

Select **Windows patch diagnostics** in the upper right of any fleet vulnerability tab to review the last scheduled evaluation. Search by device, Microsoft product, KB, CVE or status. The **Evidence** column explains each result. Select a CVE count for the associated Microsoft Security Update Guide links. Select **Close** or press Escape to return to the report. Patch checks use their own search, independent of the severity cards. They cover the latest 12 published monthly releases.

- **Missing** means the local Windows Update catalog offered the matching KB as uninstalled. A successful inventory scan and a recent successful Windows Update search after the advisory was released are required. Inventory and search must both be within seven days of evaluation. The agent reads the local cache without starting an online search.
- **Patched** means the agent reported an installed KB or a verified replacement, or the Windows build reached the published fix on the same build branch. Windows build comparisons do not apply to .NET Framework.
- **Pending reboot** means that specific update reported a required restart. A general restart flag alone leaves the status unknown.
- **Unknown** means CloneDeploy lacks sufficient evidence. A missing KB in the cache alone cannot establish exposure. Check the device's update source and scan time, refresh Windows Update and collect new inventory before re-evaluating.

Product releases outside the scope of a device are omitted. Only **Missing** contributes to detected CVEs. **Unknown** and **Pending reboot** checks with associated CVEs and risk data appear under **Potential vulnerabilities**.

CVSS describes severity. EPSS estimates the probability of exploitation in the next 30 days. Blank scores are unavailable. Check the vendor advisory before taking action, especially for Linux packages with backported fixes.

Reports apply the latest saved software assessments to current inventory. A newly seen version can remain pending until the next evaluation.
