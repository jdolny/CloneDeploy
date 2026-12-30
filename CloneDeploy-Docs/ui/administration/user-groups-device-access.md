# Device Access

Choose which device groups members of this user group can access. Administrators retain unrestricted access. The Permissions tab controls which actions a user can perform.

<div class="ui-controls-spacer"></div>

**Enable device access restrictions**

Restrictions are off by default for new and existing accounts and groups. Turning this off removes this group’s rule for its members. Without any enabled rules, device access is unrestricted.

**Included Device Groups**

A user can access devices in any group included by their own rule or an enabled user group rule. When restrictions apply and no rule includes a group, the user has no device access.

Select **All Devices** to include every enrolled, non-archived device. For example, include All Devices and exclude Servers to give access to the rest of the enrolled fleet.

**Excluded Device Groups**

An exclusion from any applicable rule takes priority over every inclusion. Selecting exclusions alone grants no devices.

Dynamic groups follow their usual sync schedule. A new device stays hidden until each excluded dynamic group has evaluated it. If an excluded group has never synced successfully, access stays blocked until it does.

**Preview access**

Review the count and up to ten matching device names before saving. The preview covers this group alone. Preview an individual user to see combined access. Normal grid filters still apply.

**Save**

Save the rule and record the change in the audit log. Remove references to a device group before deleting it.

Restricted accounts cannot create or approve devices, change device groups or shared policies, or use the standalone Imager, group power, group imaging or multicast operations. Use an unrestricted account to manage shared deployment rules, monitoring configuration and reboot coordination.
