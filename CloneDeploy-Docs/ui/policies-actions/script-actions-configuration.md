# Configuration

Store a script used for execution, a condition, or custom inventory. A script has one purpose; selecting both condition and inventory is not supported.

<div class="ui-controls-spacer"></div>

**Script type**

Choose Windows PowerShell, PowerShell 7, or Batch for Windows. Choose Bash or Zsh for macOS and Linux. The selected interpreter must be installed on the device.

**Purpose**

Choose ordinary execution, condition or inventory. Conditions determine whether work proceeds.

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
