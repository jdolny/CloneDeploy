# Agent log

Read recent output from the connected agent. Entries use UTC. The viewer is not the full server log.

<div class="ui-controls-spacer"></div>

**Filter log**

Narrow the displayed entries by text.

**Pause / Resume**

Stop or resume automatic refresh, normally about every three seconds. This changes the viewer, not agent execution.

**Refresh**

Request current log entries immediately.

**Download full log**

The download ignores the viewer filter. Linux agents export the latest 10,000 journal entries for clonedeploy-agent.service, subject to a 5 MiB download limit. Windows and macOS agents send the current agent.log without rotated archives.

## Permissions

Device View is required to open the device.
