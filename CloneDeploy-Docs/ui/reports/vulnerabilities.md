# Vulnerabilities

Open **Security > Vulnerabilities** with the Software Reports permission to identify vulnerable software on managed devices and track remediation. To monitor new CVEs and active exploitation, see **Threat advisories**.

Only high-confidence matches contribute to vulnerability totals and digest emails. The overview counts unique CVEs, affected devices and installations across active inventory. A single CVE can apply to several versions and devices.

**Tasks > Task Scheduler > Update vulnerability database** runs every six hours by default. Use **Run Now** to import immediately. Disable automatic scheduling to stop periodic downloads, evaluation and vulnerability digest entries. Previous results remain available. Manual runs still work.

The server downloads public [NVD application criteria](https://nvd.nist.gov/vuln/data-feeds), [official CVE List](https://github.com/CVEProject/cvelistV5/releases), [CISA KEV](https://github.com/cisagov/kev-data) and [FIRST EPSS](https://www.first.org/epss/data.html) over HTTPS. No inventory is submitted. The first run downloads historical feeds by year. A failure leaves the previous published evaluation in place. Check task history and the last evaluation time before relying on results.

## Investigate a finding

Start with **Detected vulnerabilities**. Select a device count to see the affected devices, then select a device name to open its **Vulnerabilities tab**. Check **Potential vulnerabilities** for uncertain matches and **Software coverage** for applications that need identification.

After remediation, collect inventory and run the evaluation again. A CVE can also disappear because of revised advisory criteria, an exclusion, an archived device or stale patch evidence. Check the device’s installed version or patch status to confirm the fix.

## Device exclusions

Review unexpired exclusions under **Manual exclusions**. Users with Device Edit permission can exclude a CVE from **Device vulnerabilities** and restore it from either page. Each exclusion covers one device and software product. Active totals and digests omit that match while software coverage and past evaluations retain the evidence.

## Windows and .NET Framework

On the first evaluation with Windows patch evidence, the server downloads the latest 12 published monthly releases from the [Microsoft Security Response Center](https://api.msrc.microsoft.com/cvrf/v3.0/updates). The task checks the release index on each run and refreshes revised months. It caches compact product and KB records. The rolling window limits coverage of older CVEs. An import failure leaves the previous evaluation visible.

Request fresh inventory from the Windows device, then run **Update vulnerability database**. Open **Windows patch diagnostics** in the upper right of **Security > Vulnerabilities**. The checks use the Windows release, architecture, build revision, Framework releases and local Windows Update evidence. Coverage is limited to recognized Windows 10, Windows 11 and Windows Server 2016 through 2025 product names and matching .NET Framework records. Other Microsoft products require separate evaluation.

Only missing updates backed by a recent Windows Update offer contribute to detections, history and digests. Each device with missing Microsoft fixes counts as one additional affected installation. A missing security update can address many CVEs. The report does not establish that each vulnerable feature is enabled or exposed.

## Linux packages

Collect fresh inventory from the Linux device and run **Update vulnerability database**. Distribution checks apply to Ubuntu, Debian, RHEL and Rocky Linux. Explicit manual product mappings take precedence. Inventory without distribution evidence uses application matching.

For **Ubuntu and Debian**, the server downloads [OSV distribution data](https://google.github.io/osv.dev/data/) for each distribution present. Allow about 1 GB of temporary disk space for Ubuntu and 100 MB for Debian in addition to the other feeds. The server caches source package ranges and checks for changes daily. Large updates can trigger another bulk download. On a refresh failure the server logs a warning and uses the last successful cache when available.

The evaluator compares the installed source version with the release-specific affected range, including epochs and distribution revisions. A range without a fixed version appears under **Potential vulnerabilities**. Ubuntu Pro and ESM subscriptions are outside this check. Custom packages and third-party repositories may share source names with distribution packages. Verify their origin before acting.

For **RHEL and Rocky Linux**, inventory queries DNF for applicable security updates with CVE references. Coverage depends on enabled repositories, subscriptions and available advisory metadata. A failed query appears in inventory warnings. Previous matches for unchanged packages stay visible with partial coverage. Packages without previous evidence remain unmatched. Collect inventory again after changing repositories or applying updates.

## Application matching

CloneDeploy ships with a local software mapping catalog. The server applies these definitions during evaluation. Catalog updates arrive with server releases. Windows rules check the application name and publisher, and selected macOS rules use the bundle identifier. Other software still uses the standard name and vendor checks.

The first CVE List import downloads a compressed snapshot (about 710 MB as of December 2026). Allow at least 2 GB of temporary space. The server keeps compact vendor ranges and normally downloads only changes. A gap of more than 14 days triggers a new snapshot. If this optional source is unavailable, the server logs a warning and uses the saved ranges when available.

When NVD supplies only an upper limit, CloneDeploy can add a missing lower bound from the official CVE record. The vendor, product and upper limit must agree. Select the confidence label to see which criteria were used.

Administrators can select **Vulnerability summary** in their email digest options. Daily summaries group newly detected high, critical or known exploited CVEs across the fleet. Weekly summaries include the outstanding count. Initially detected vulnerabilities establish a baseline and generate no new-CVE notices.
