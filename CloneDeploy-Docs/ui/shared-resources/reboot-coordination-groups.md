# Reboot Coordination Groups

Configure group membership and availability requirements for coordinated policy-triggered server reboots.

<div class="ui-controls-spacer"></div>

**Search / column filters / paging**

Search names and descriptions. The list shows the group name, description, member count and minimum available peers. Select a name to open the editor.

**New / Edit**

Creating and editing use the same dialog. Cancel discards unsaved changes. Create or Save stores the configuration.

**Name / Description**

Names are required and unique without regard to case (up to 200 characters). Description is optional (up to 2000 characters).

**Members / Search servers / Members selected**

Select at least two provisioned, non-archived Windows servers. Server detection uses the reported Windows platform and OS caption containing “server”. Each device can belong to only one coordination group. Devices assigned elsewhere cannot be selected. Existing members that are no longer eligible are shown so they can be removed. Search and paging do not discard selections.

**Require all other members available**

Enabled by default. Sets the availability requirement to every other member in the group. This requirement adapts to membership changes.

**Minimum other servers available**

Disable the all-members setting to specify a minimum from 1 to the number of members minus 1. In a three-member group, 2 requires both peers; 1 permits a reboot while one peer is unavailable. The peer minimum is separate from the one-at-a-time reboot limit.

**Check-in freshness (minutes)**

Applies to the **other servers in the group**, when a server asks to reboot. It answers: “How old can their last reports be for us to still count them as available?” Both the agent check-in and coordination heartbeat must be within this many minutes.

For example, Server A asks to reboot at 02:00 and requires Server B to be available. With freshness set to 5 minutes, B counts as available if both reports arrived at or after 01:55. If B last checked in at 01:52, A's reboot is deferred. This setting does not make A wait 5 minutes before rebooting; it checks the age of B's reports at the time of the request.

Default: 5 minutes; range: 1–60. Recent reports confirm agent contact, not the health of services such as AD or DNS.

**Stabilization (minutes)**

Controls how long to wait after the rebooted server's agent confirms a new Windows boot before another member may reboot. The agent must continue reporting throughout this period; a heartbeat gap longer than 90 seconds or another boot restarts the wait. For example, if the agent confirms its new boot at 02:03 and stabilization is 5 minutes, another member can become eligible at 02:08. Default: 5 minutes; range: 1–60.

**Recovery timeout (minutes)**

Applies to the **server given permission to reboot**. It answers: “How long do we allow this server to restart, reconnect, and finish stabilization before someone needs to investigate?” The timer starts when reboot permission is granted, so it includes the reboot countdown as well as the restart and stabilization.

For example, Server A gets permission at 02:00 with a 30-minute recovery timeout and 5-minute stabilization. If A confirms its new boot at 02:03 and keeps reporting, stabilization finishes at 02:08 and the group can allow another reboot immediately; it does not wait until 02:30. If recovery and stabilization have not finished before 02:30, the group shows **Needs recovery review**. Further reboots stay blocked until an administrator reviews and resets the group, even if A returns later.

Default: 30 minutes; range: 5–1440 and greater than stabilization.

**Delete / Delete selected**

Confirm to delete groups and their membership assignments. Devices are not deleted. Concurrent changes or conflicting membership are rejected; reload before trying again.

## Permissions

Reboot Coordination View permits viewing groups and their member choices. Reboot Coordination Edit permits creating, editing and deleting groups. Grant both for management access. Administrators have access automatically.


## Coordinated reboot behavior

Policy-triggered reboots (including conditional modes), web UI reboots, and Windows-agent imaging restarts request the same server reservation immediately before restarting. Only one reservation is active per group, including across multiple CloneDeploy server instances. Other members must satisfy the group's minimum, recent agent check-in and recent coordination-heartbeat requirements. Archived or unprovisioned peers do not count.

The local agent also refuses a reboot while Windows Update reports installation/uninstallation in progress. Policy windows and logged-in-user requirements still apply. If the server cannot confirm coordination, the reboot is deferred. There is no unattended reboot retry queue.

A deferred policy remains successful and records the coordination reason in its result. It tries again only when an eligible reboot policy next runs; one-time policies are not automatically rerun. Use a repeating reboot-only policy within a maintenance window if desired. A deferred web UI request reports its reason and requires a manual retry.

Normal shutdown and image preparation are blocked for group members. Image preparation can remove or reset the agent, preventing reliable recovery confirmation. Manual OS restarts, Windows-initiated restarts, and restart commands inside arbitrary scripts or installers are outside this mechanism.

## Status and recovery

Use **Refresh** to reload the list. **Status** shows Ready, Rebooting, Stabilizing, or Needs recovery review, with the reservation owner and start time.

The reservation is stored in the database and survives agent service restarts and CloneDeploy server restarts. A service restart on the same Windows boot does not confirm recovery. The owning agent must report a different Windows boot and continue reporting through the stabilization interval. A heartbeat gap longer than 90 seconds restarts stabilization. A second reboot also restarts stabilization.

The recovery timeout never automatically releases a reservation. Late recovery, uncertain command delivery, or a reboot that fails to start can require manual review. Group edits and deletion are blocked while a reservation exists.

**Review and reset** is available after the timeout and requires Edit permission plus a fresh coordination heartbeat from the owning agent. Before confirming, verify that the server has recovered, no reboot is still scheduled, and another member can safely restart. The reset is audited. If the owner is offline, restore its agent connection first. Resetting does not issue a reboot; the next request must still pass the group's availability checks.
