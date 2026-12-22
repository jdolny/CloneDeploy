# Network dependencies

Open a [network target](targets.md) and select **Dependencies**, or open **Monitoring > Dependencies** on a managed device. Monitoring Edit is required to change dependencies.

## Trace a dependency

**Upstream dependencies** shows the saved parent paths. **Downstream dependents** shows the children that rely on this device or service. Select the arrow beside a name to expand or collapse that branch. Each branch shows ten entries at a time. Select **Show more** to reveal the next ten. Select a name to open its monitoring details.

The status beside each name describes the device or service. The check name and status describe the parent check that controls that path. A device can remain healthy when one of its two parent paths fails. The view refreshes every 30 seconds without discarding unsaved edits. Managed devices appear only with Device View permission.

## Configure parents

1. On each parent target, assign a ping, TCP port, HTTP, SNMP system or internet connectivity check directly or through an enabled network profile. Choose a check that reflects whether the path to the child is working.
2. On the child, search **Parent and availability check** and select a target and check together.
3. Add a second parent only for a redundant path. Select **Save**. To remove a parent, select the close icon beside it and save.

For example, assign a core switch as the parent of an access switch, then assign the access switch as the parent of a printer. If the core switch stops responding, both downstream devices show **Unreachable**. Circular dependencies are rejected.

All configured paths must fail for a child to become unreachable. A fresh failed result on the selected check counts even during its alert delay. Other checks on the same parent do not affect the dependency. A disabled parent, unavailable probe, missing check or stale result does not establish a failure.

While a child is unreachable, network polling and managed device offline evaluation pause. Existing incidents stay open. Agents can still report local events. Notifications for unreachable children are suppressed, including queued deliveries. When a path returns, evaluation resumes using fresh results. Remove parent references before deleting a parent target.
