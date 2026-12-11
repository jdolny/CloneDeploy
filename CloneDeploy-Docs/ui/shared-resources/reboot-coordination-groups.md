# Reboot Coordination Groups

Configure group membership and availability requirements for coordinated policy-triggered server reboots.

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

Maximum age of a peer's agent check-in to consider it available. Default: 5 minutes; range: 1–60. Availability does not prove that AD, DNS or other services are healthy.

**Stabilization (minutes)**

Configured wait after a returning agent confirms a new boot, before the next coordinated reboot. Default: 5 minutes; range: 1–60.

**Recovery timeout (minutes)**

Configured deadline for flagging a reboot that has not recovered for review. Default: 30 minutes; range: 5–1440 and greater than stabilization. A timeout must not automatically permit another reboot.

**Delete / Delete selected**

Confirm to delete groups and their membership assignments. Devices are not deleted. Concurrent changes or conflicting membership are rejected; reload before trying again.

## Permissions

Reboot Coordination View permits viewing groups and their member choices. Reboot Coordination Edit permits creating, editing and deleting groups. Grant both for management access. Administrators have access automatically.
