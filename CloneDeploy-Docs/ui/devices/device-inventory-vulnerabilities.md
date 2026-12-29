# Device vulnerabilities

Open a device and select **Vulnerabilities** in its navigation menu. This tab requires Device View permission. Review **Detected vulnerabilities** and **Potential vulnerabilities**. To check for unassessed versions, open **Security > Vulnerabilities > Software coverage**. Archived devices are excluded.

Both tabs start **By software**. Expand a software name to see CVEs and affected versions. Each group counts distinct CVEs across all matching versions. Select **List by CVE** for a flat list ordered by CVE identifier. The view selection carries over when you switch between the two tabs.

Select **Critical**, **High** or **Known exploited** to filter the current tab. Select the active card again to clear the filter, or select another card to switch filters. Changing tabs clears the card selection. Search works within the selected category.

**Affected software** counts distinct software names across all pages of the filtered results. Multiple CVEs or versions with the same name count once. The **Potential vulnerabilities** tab shows a separate count for software that needs verification.

The cards count distinct CVEs on the current tab. **Detected vulnerabilities** counts high-confidence matches. **Potential vulnerabilities** counts matches that need verification. A CVE can affect several installed versions and appear on more than one row. Known exploited CVEs may also count toward a severity.

Windows and Microsoft .NET Framework appear alongside other software. **Detected vulnerabilities** includes confirmed missing updates. **Potential vulnerabilities** includes CVEs with an unknown patch status or a pending restart. Patched updates and checks without a CVE stay out of both lists.

Search for a KB number or select the confidence label to see the update evidence. Select a Microsoft patch CVE to open its Microsoft advisory. For all patch statuses, open [Security > Vulnerabilities > Detected vulnerabilities](../reports/vulnerabilities-findings.md) and expand **Windows and .NET Framework patch checks**.

For Ubuntu, Debian, RHEL and Rocky Linux packages, compare **Version** with **Fixed version**. Select the confidence label to see the release and package evidence. Ubuntu and Debian fixes refer to the source package version, which can differ from the installed binary version. RHEL and Rocky Linux use DNF security updates from the latest inventory.

## Manual exclusions

With Device Edit permission, open the three-dot menu at the right of an active CVE row and select **Exclude vulnerability**. Choose a **Reason**, such as **Not applicable**, and optionally add **Notes**. Keep **Only this version** selected to limit the exclusion to that version. Clearing it covers all versions of the same software on this device, including future versions. New exclusions remain in effect until you restore them. Select **Exclude vulnerability** to save or **Cancel** to leave the result active.

Use **Status** to show **Active**, **Manually excluded** or **All** on either tab. Counts reflect the selected status. Excluded rows show **Manually excluded** under the CVE. Open the three-dot menu and select **View exclusion details** for the reason and author. Select **Restore** and confirm to remove the exclusion immediately.

If a version is no longer installed, review its exclusion under **Security > Vulnerabilities > Manual exclusions**. Version-specific exclusions apply again if that same version returns. Exclusions created with an expiration date in an earlier release still honor that date.

Manual exclusions leave software coverage and past history intact. Active device and fleet counts and email digests omit excluded matches. Another device or software product may still have the same CVE.

After an update, request fresh inventory and allow the scheduled evaluation to complete. Check the last evaluation time (shown in your browser’s local time zone) and vendor advisory before interpreting a cleared finding.
