# Actions

Actions run from top to bottom. Sequence order expresses dependencies; policy priority does not.

<div class="ui-controls-spacer"></div>

**Edit Actions / View Actions**

Opens the action catalog and execution order. Active policies are read-only here.

**Search actions / Action type**

The catalog shows actions compatible with at least one selected policy platform.

**Add / drag into execution order**

Adds an action to the pending sequence.

**Platforms**

Each assignment inherits the policy platforms that the action supports. Change the checkboxes to limit that assignment. **Use policy defaults** restores inheritance. Editing an assignment leaves other policies using the same action unchanged.

For example, add a Windows MSI, a macOS PKG and a Bash installer to one policy. Limit the Bash installer to Linux because both Linux and macOS support Bash. Each device receives only its applicable actions in their original order. Check that the interpreter, executable and dependencies exist on the selected devices.

A condition must run on every platform selected for its action. A **Go to action** destination must also be present on all those platforms.

**Move up / Move down / drag handle**

Changes execution order.

**Remove**

Removes an assignment from the sequence without deleting the shared action.

**Condition script / If condition fails / Next action**

Sets per-action gating and its failure response. Go to action requires a condition and a valid destination in the sequence.

**Save Actions / Cancel**

Commits the sequence or discards dialog edits.

**Run inventory**

Collects inventory after actions. Use an earlier inventory-only policy when a scan must precede other work.

**Remote access**

Leave Not Configured. Disabled, Enabled and Force Reinstall are retained in the editor but unsupported by the agent. Selecting them causes policy execution to fail. Use the device Connect panel for supported remote viewing.

**Run login tracker**

Collects login tracking as a built-in policy function.

**Save built-in functions**

Commits these functions separately from the action sequence. Domain join belongs in a Join Domain action.

## Permissions

Access requires Policy View permission.
