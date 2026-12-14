# User groups

Group application users to share access grants. These groups do not target devices or synchronize Active Directory group membership.

<div class="ui-controls-spacer"></div>

**Search and create**

Create a group with New User Group and a name. Open a group name for its settings.

**Search**

Find groups by name.

**Delete / Delete selected**

Removes groups after confirmation. Review the effect on membersâ€™ effective access first.

**General**

Maintain the groupÃ¢â‚¬â„¢s identifying name.

**Members**

Choose which application accounts receive this groupâ€™s grants.

**Add user**

Adds an available application user to the pending membership list.

**Remove user**

Removes a user from the pending list, without deleting their account.

**Save Users**

Commits membership changes.

**Permissions**

Group permissions are added to membersÃ¢â‚¬â„¢ direct permissions and grants from other groups. A No value means this group does not grant the permission; it does not override another grant.


**Name (New User Group dialog)**

Enter a required group name up to 200 characters.

**Membership**

Choose Admin or User membership. Admin grants full administrator access to members; User uses the group's configured permissions.

**Require web MFA (AD / Local)**

Requires web MFA for members signing in with AD or local passwords. Admin membership forces this requirement on.

**Require web MFA (Entra)**

Requires MFA for members using Microsoft Entra sign-in.

**Require imaging MFA**

Sets the imaging MFA requirement for members independently of web MFA.

**Create / Cancel**

Creates the group with these settings, or discards the dialog. Creation does not add application users or directory groups; assign them after opening the group.

## Permissions

Administrator access is required.
