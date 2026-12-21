# Configuration

Choose one purpose for each script.

<div class="ui-controls-spacer"></div>

**Script type**

Choose Windows PowerShell, PowerShell 7, or Batch for Windows. Choose Bash or Zsh for macOS and Linux. The selected interpreter must be installed on the device.

**Purpose**

Choose Deployment, Condition, Custom inventory or Monitoring. Conditions determine whether work proceeds.

For **Monitoring**, save the action and select it under [Monitoring > Managed Devices > Add Devices > Add check > Custom > Script](../monitoring/monitors.md#custom-scripts). The check controls the schedule, timeout and alert behavior. Monitoring scripts run as the agent service account without attachments or Run As credentials. They are excluded from policy and direct action deployments. Editing a script used by a check requires Deploy actions permission and updates all checks using it at the next agent check-in.

Use exit code 0 for OK, 1 for warning, 2 for critical or 3 for unknown. Put a short diagnostic message on standard output. This text can appear in the alert timeline and notification emails. Keep credentials and personal information out of script output.

For custom inventory, assign the script to a device policy with **Collect inventory** enabled. The agent records the last nonempty line of standard output at the configured inventory times. On Linux, a Bash script containing `uname -r` records the kernel release. Find the result under **Device → Inventory → Custom Inventory**. A failed condition, unsuccessful exit, blank output or output of 4,000 characters or more preserves the previous value.

**Script contents**

Edit the script body in the code editor; save the action configuration to retain it.

**Working directory / Arguments**

Controls the scriptâ€™s starting directory and supplied parameters on the device.

**Timeout / Success exit codes**

Timeout is in minutes; zero uses the agent default of 60 minutes. Success codes are comma-separated integers, for example `0,3010`.

**Run As**

Select an optional managed credential where the execution context allows it.

**Log standard output / Log standard error**

Records selected output streams in action results. Do not write secrets to them.

**Save changes**

Saves the edited action without executing it.

## Permissions

Access requires Policy View permission.
