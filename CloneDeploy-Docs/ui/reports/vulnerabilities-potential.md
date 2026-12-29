# Potential vulnerabilities

Select a device count to open the list of potentially affected devices for that CVE and software version. Select a device name to open its **Vulnerabilities** tab. Select **Close** or press Escape to return to the findings.

Use **By software** to expand one product or **List by CVE** to compare findings across products. The **Critical**, **High** and **Known exploited** cards count potential matches separately from detected vulnerabilities. Use **Status** to include manually excluded matches.

Select **Low** in the Confidence column to see the installed version, matching product, published criteria and reason for review.

For Windows and .NET Framework, **Unknown** or **Pending reboot** can leave a fix unverified. Select the confidence label to see the KB and reason, or open **Windows patch diagnostics** to review the patch evidence across devices.

An advisory may list every version of a product without identifying the affected releases. A year-based version limit such as 2022.x and an installed version such as 26.x can use different numbering schemes. A one-sided limit alone cannot confirm a match in this case. Other advisories depend on conditions such as a particular edition or configuration. Check the vendor advisory to verify applicability. A critical severity rating describes the vulnerability itself. It does not tell you whether this installation is affected.

These matches are excluded from vulnerability totals, affected device counts, history and email digests. If a more specific rule also matches the same installation and CVE, it appears once in **Detected vulnerabilities** with the stronger evidence.
