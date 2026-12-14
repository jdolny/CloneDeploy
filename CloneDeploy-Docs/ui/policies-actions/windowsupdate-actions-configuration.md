# Configuration

Use the device’s configured Windows Update source. This action does not change its source or WSUS configuration.

<div class="ui-controls-spacer"></div>

**Operation**

Select the available scan/install mode. Approved installation is limited to revisions approved in Windows Update reporting; an empty approval set installs nothing.

**Timeout (minutes)**

Maximum time allowed for the update action.

**Save changes**

Saves update behavior. Available, non-hidden updates are considered. Restart requirements are reported with exit code `3010`, which this action treats as success. The update action itself does not schedule a restart. Configure the policy's **Reboot if required** or **Reboot if required and no users logged in** completion behavior to restart conditionally after the batch finishes, subject to its allowed window and Windows Update activity checks. Alternatively, use Don't reboot and a separate recurring reboot-only policy. Deferred restarts are checked again on a later eligible policy run; use a recurring schedule for automatic retries. Deferral does not create an independent reboot timer.

## Permissions

Access requires Policy View permission.
