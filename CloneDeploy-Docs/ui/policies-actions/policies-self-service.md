# Self Service

Manage login-policy user targets and the independent audience that can run a policy in the portal. Self service requires an active policy.

<div class="ui-controls-spacer"></div>

**Offer this policy in self service**

The Windows and macOS portals show policies that match the user audience and the platform selection on **General**. The platform filter applies even when device targeting is optional. A policy with assigned actions stays hidden when none apply to the device. A standalone check-in or inventory policy can still be offered without assigned actions.

**Offer a check-in through the portal**

1. Create a policy named **Check In Now**. On **Triggers & Timing**, set **Run when** to **Self Service Only**. Enable **Allow users to request an agent check-in** below **Run as** and save. Leave execution set to **Install**. No action is required.
2. On **Self Service**, enable **Offer this policy in self service** and choose the authorized audience. To limit requests to specific devices, enable **Restrict self service to device targets** and assign those devices under **Targeting**.
3. Save and activate the policy. Eligible users can select **Run** in the portal to request a check-in on their own device. Review requests in self-service history.

**Portal category / display name / description / icon**

Controls portal organization and presentation. Empty display name uses the policy name.

**Success message / Failure message**

Enter up to 1,000 characters per message. Leave either field blank to keep the usual portal status without an extra notification for that result. The notification uses the portal display name or, if blank, the policy name.

Windows and macOS agents send the matching notification only to the user who requested the run. The agent uses the final policy result, even when **On error** is set to **Continue**. Skipped, not-applicable and interrupted runs do not send a custom message. Automatic runs and requests rejected before execution do not send one either.

The server captures both messages when it authorizes the request. For a check-in policy, a successful result confirms the request. Other policies may still be running.

**Custom PNG / Remove custom icon**

Uploads a logo up to 64 KiB and 512 by 512 pixels, or returns to the built-in icon.

**Self-service audience**

Choose a reusable user audience or any signed-in Windows user. Any-user mode includes local accounts and requires matching device targets.

**Restrict self service to device targets**

Limits where eligible users can launch the policy.

**Automatic login audience**

Optional single audience for automatic login policies. When device targets also exist, both must match.

**Self-service user audience**

Required single audience when offering directory-based self service. It may differ from the login audience.

**Create audience / Manage audiences**

Opens Shared Resources → User Audiences in another tab. Add included and excluded users, groups and OUs there.

**Refresh audience choices**

Loads newly created audiences without discarding unsaved policy settings.

**Check selected user**

Previews eligibility against saved/current directory information.

**Reload user access / Save user access**

Reloads or saves user targeting. Existing admitted runs continue; changes affect later admission.

**Execution behavior**

Manual runs retain execution permissions, conditions and completion actions but bypass automatic schedules/frequency. Empty directory audience grants no self-service access.

Audience exclusions override inclusions. A missing or unavailable exclusion causes its audience to grant no access until resolved. Audience changes affect all policies using it, without republishing. The any-user option ignores the directory audience and continues to require matching device targets.


**Audience review dialog**

The activation review can display the resolved automatic-login and self-service users, or the any-interactive-user mode. This is a read-only preview of current saved membership. Close returns to the review without changing the audience.

## Permissions

Access requires Policy View permission.
