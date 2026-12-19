# Execution

Configure run behavior and whole-policy conditions. Use action order for dependencies and separate machine policies for operations unavailable to user-context runs.

<div class="ui-controls-spacer"></div>

**On completion**

**Don't reboot**

Never requests a completion restart.

**Reboot**

After successful installation, whether or not a restart is needed.

**Reboot if no logins**

After successful installation, only if nobody is logged in.

**Reboot if required**

After successful installation, only when an action or the operating system reports a pending restart.

**Reboot if required and no users logged in**

The same conditional checks, plus no logged-in users, including disconnected sessions.


Completion restarts are scheduled after the current policy batch finishes, with a 60-second countdown. Cache-only runs do not trigger completion restarts. Windows and Linux support both **Reboot if required** options. macOS does not support either option.

**Conditional reboot checks**

On Linux, the agent checks /run/reboot-required and uses the optional needs-restarting plugin on RPM systems. The no-users option requires loginctl to confirm there are no active sessions.

On Windows, the conditional options recheck the policy's allowed window using the device's local time, including after a manual run. They defer if Windows Update reports installation or uninstallation in progress, if the machine/session state cannot be read, or if a policy in the batch failed or was interrupted. The no-users option also defers while any user is logged in. These checks apply even when the policy has no Windows Update action.

Windows checks for action exit code `3010` during the current boot, a Windows Update restart requirement, or a pending Component Based Servicing (CBS) reboot. The agent logs each signal and whether Windows Update is busy. It also logs pending file renames for diagnosis. Pending file renames alone never trigger a conditional restart.

Action-reported requirements survive an agent restart and are discarded after a Windows reboot. For custom actions, include `3010` in their success codes if it means successful execution requiring a restart. Windows Update actions already accept `0` and `3010`.

When a restart is deferred, the agent logs the reason and leaves the requirement pending. It rechecks on a later **eligible policy run**; deferral does not override the trigger, frequency, conditions, or assignments, and does not create an independent reboot timer. Use a recurring schedule, not Once Per Computer, when you want automatic retries. A restart requirement never authorizes a reboot by itself.

[Windows Update's busy check](https://learn.microsoft.com/en-us/windows/win32/api/wuapi/nf-wuapi-iupdateinstaller-get_isbusy) is a point-in-time observation, not a lock against another management tool or Windows starting work afterward. The check occurs before scheduling the countdown. These options do not control Windows' independent restart policies. If an existing unconditional reboot policy also requests a restart in the batch, its existing behavior takes precedence.

**Nightly updates and reboot-only policies**

For a combined workflow, configure a recurring machine policy to install approved updates during a nighttime allowed start window, then select one of the conditional reboot options. Installation may finish after the window closes; the conditional restart will then be deferred. A restart already required before update installation can also trigger the conditional restart.

For separate maintenance windows, leave the installation policy set to Don't reboot. Create a machine policy with **Execution type: Install**, no actions, a recurring trigger/frequency, a restart window, and a conditional reboot option. It checks pending restart state without installing updates. Order it after installation policies when they share a run. An empty policy still needs a conditional reboot behavior (or another supported policy behavior) to be activated.

**Execution type**

Install downloads content and executes actions. Cache downloads policy files without executing actions.

**On error**

Abort Current Policy stops the current sequence; Abort Remaining Policies also stops later policies in that run; Continue allows the sequence to proceed after an action failure.

**Execution priority**

Lower numbers are considered first among eligible policies; default 100. Does not alter schedules or guarantee dependencies.

**Condition script / If condition fails**

Optional whole-policy condition. If it fails, record Not Applicable, Skipped, Success or Failed according to the selection. Go to action is available only for action-level conditions in the sequence.

**Log level**

Full includes detailed execution logging; Hidden Arguments suppresses command arguments in execution logging; None suppresses policy detail reporting. Avoid embedding secrets in output regardless of this setting.

**Auto archive / Archive after days**

The editor stores None, When Complete or After Xdays (with a positive number of days). The server does not archive policies automatically. Use Archive from the policy actions when needed.

**Remove install cache**

Removes cached policy files after a successful Install run. Cache-only runs retain their files.

**Skip sending results to server**

Suppresses server result reporting; this reduces the evidence available in history.

**Save Execution**

Commits run behavior and advanced options.

## Permissions

Access requires Policy View permission.


## Reboot coordination

For devices in a Reboot Coordination Group, every policy reboot mode also requires a server reservation. Other members must meet the group’s availability requirement, and only one member can reboot at a time. The agent checks Windows Update activity, the policy window and applicable logged-in-user restrictions immediately before rebooting.

If coordination is denied or unavailable, the policy remains successful and records that its reboot was deferred, subject to the policy’s reporting settings. There is no background retry queue. A later eligible policy execution checks again; a policy configured to run only once is not automatically rerun. For repeated checks, use a recurring reboot-only policy during the desired maintenance window.
