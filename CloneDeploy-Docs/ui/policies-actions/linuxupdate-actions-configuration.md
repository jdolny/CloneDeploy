# Linux Update configuration

Choose the operation to run when a Linux device executes this action. Save the configuration before activating the policy.

<div class="ui-controls-spacer"></div>

**Install all updates**

Apply eligible package updates from the device’s configured repositories.

**Install security updates**

Apply updates identified by security origins on APT or advisories on DNF.

**Install selected packages**

Update installed packages matching the exact names entered.

On DNF and DNF5, **Install all updates** allows a package to replace an obsolete package. **Install security updates** requires a matching advisory for the replacement. **Install selected packages** skips replacements. Excluding either the installed name or the replacement name blocks the replacement.

Separate package names with commas, spaces or new lines. Use names such as `curl` and `openssl`. Wildcards, repository paths and version expressions are invalid. Excluded packages stay visible in the report. Dependencies can require additional packages. A blocked dependency can prevent the transaction.

A new action stays unconfigured until you choose an installation operation and save it. **Refresh repository metadata** is enabled by default for installation actions. Turning it off uses cached metadata first. If a DNF or DNF5 cache-only scan fails, the agent refreshes metadata and retries the scan once. It never repeats the installation during this retry. **Timeout** accepts 1–1440 minutes and defaults to 120. After installation begins, the agent waits for the package manager to exit before handling a timeout to avoid interrupting a database write. A busy package manager or missing dependency can fail the action. Check the host package manager logs before retrying.

APT requires the distribution’s `/usr/bin/python3` and `python3-apt`. DNF and DNF5 need repoquery support and advisory metadata for security selection. A security action with unclassified candidates and no usable classification fails without installing anything. It never falls back to installing all updates. The agent leaves repository configuration and automatic update schedules in place. It does not request distribution upgrades.

See **Linux Updates** for the pending packages reported by each device.
