# Enrollment

Control how agents join the installation. After enrollment, agents authenticate using their device certificates rather than the shared enrollment key.

<div class="ui-controls-spacer"></div>

**Windows device names**

Windows agents report the local DNS host name without its domain suffix. If that name is unavailable, the agent uses the NetBIOS name. Existing devices update their displayed name at their next successful check-in. No re-enrollment is needed.

For a full reset before that first check-in, the server can associate a longer name with a legacy 15-character record when the hardware uniquely matches. A shared prefix alone cannot establish identity. Review older records that have no hardware identifiers before a full reset. Computer rename and domain join rules are unchanged.

**Enrollment Rules**

Set the enrollment mode, approval requirements and request limits.

**Enrollment Key**

Generate, rotate or reveal the key used for initial registration. Protect it as an installation secret.

## Permissions

Administrator access is required.
