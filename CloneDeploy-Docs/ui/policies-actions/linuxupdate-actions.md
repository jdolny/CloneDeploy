# Linux Update actions

Create the action under **Policies and Actions → Linux Updates**, then assign it to an install policy. Every full Linux inventory checks for pending packages automatically. Schedule an installation policy only when you want devices to apply updates. Use a smaller group first to test installations.

## Create an action

Choose **New Linux Update action**, enter a name and optional description, then choose **Create**. **Cancel** discards the draft. Use **General** to edit the name, description and tags. Save changes before switching tabs.

Open **Configuration** to select all updates, security updates or specific packages.

## Assign a policy

1. Set the policy to run at startup, at check-in or at both events. Choose **Install** as the execution type.
2. Add the Linux Update action under **Actions**. Set the frequency, allowed start window and error behavior. Choose the reboot behavior under policy completion.
3. Assign the policy to Linux devices or a dynamic group with **Platform** equal to **Linux**. Activate it.

Only Linux devices receive the Linux Update action. Other platforms can receive compatible actions from the same policy. A reboot is requested only if the policy permits it and its window is still open. The agent checks `/run/reboot-required` and, on RPM systems, the optional `needs-restarting` plugin. A no-login reboot also requires a successful session check.

## History and relations

**History** records action changes. **Relations** lists policies using the action. See **Linux Updates** for per-device results. Archive an action to remove it from active selection, or restore it for reuse.

## Permissions

Policy View allows reading actions. Policy Edit allows creating and changing actions.
