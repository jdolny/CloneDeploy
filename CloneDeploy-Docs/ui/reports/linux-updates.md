# Linux Updates

Open **Reports → Linux Updates** with the Linux Updates report permission. Select a device name to see the pending package list and recent runs. Device viewers can also open **Inventory → Linux Updates** on a Linux device.

Every full Linux inventory checks for pending packages, including scheduled, on-demand and policy-triggered collections. No update policy is required. Inventory never installs packages. A failed scan leaves the previous package list in place and adds an inventory warning.

On DNF and DNF5, a pending replacement appears under its new package name. The installed column identifies the package it replaces when there is one matching source. Dependencies that the package manager adds during installation are not separate pending updates.

If a DNF or DNF5 cache-only scan fails, the agent refreshes repository metadata and retries the scan once. The agent journal includes the failed command and diagnostic output.

The agent reuses repository metadata for six hours by default and checks installed versions on each collection. To change the interval, set `CLONEDEPLOY_METADATA_CACHE_MINUTES` in a systemd service override and restart the agent. Use 0 to refresh every time or up to 10080 minutes for a week.

[Linux Update actions](../policies-actions/linuxupdate-actions.md) install updates and rescan after installation. If the package manager succeeds but verification fails, the action succeeds with a warning in the run details. The previous pending list and scan time remain in place until the next successful scan. Inventory scans do not create policy history entries or replace the last installation result.

- **Up to date** counts devices with a successful latest run, no pending packages and a scan within seven days.
- **Missing updates** and **Security** use the last successful package list. Held or excluded packages can remain pending.
- **Reboot required** shows positive reboot indications. Unknown means the agent could not establish the state.
- **Failed** shows devices whose latest update action failed. An unsuccessful scan preserves the previous list.
- **Overdue** includes devices with no successful scan or a scan older than seven days.

Filters can overlap. Times are in UTC. The last 20 runs include the operation, result, policy run ID and verified package version changes. A successful installation with packages still pending may reflect holds, exclusions or selection rules. Review the host package manager logs for dependency and repository errors.

Security coverage depends on repository metadata. Third-party APT origins may be unclassified. An empty DNF security query with pending updates is treated as unknown because a repository may lack advisory metadata. If at least one advisory matches, security counts reflect the available advisories.
