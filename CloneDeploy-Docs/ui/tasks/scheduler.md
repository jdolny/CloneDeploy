# Task Scheduler

Control recurring server maintenance and import jobs. These are server tasks, separate from an agent policy’s trigger and timing.

<div class="ui-controls-spacer"></div>

**Tasks**

Review last/next-run and result information for each task before changing its schedule.

**Run Now**

Requests one execution of that server task using saved settings.

**Automatic scheduling**

Enables or disables recurring execution of the task.

**Schedule**

Selects a shared schedule for recurring runs.

**New schedule**

Creates a reusable schedule; interval schedules have a five-minute minimum.

**Save**

Saves the task’s enabled state and schedule. A saved schedule does not itself run the task immediately.

**Update security news** collects articles hourly from the publishers selected in **News feed settings**. It supplies both Security news and Emerging threats. The threat advisory and vulnerability tasks run independently.

**Update threat intelligence** checks public threat feeds hourly and records daily EPSS trends. Disable the task to pause automatic refreshes and threat emails. The separate **Threat intelligence** page shows the latest saved data.

**Update vulnerability database** refreshes public CVE, Microsoft security update, KEV and EPSS data, uses the bundled product mapping catalog and evaluates installed software every six hours by default. Disable automatic scheduling to pause updates and evaluation. See **Vulnerabilities**.

**Email digest delivery** checks user subscriptions through a five-minute interval schedule. See Application user Options — scheduling and delivery status.

**Check device group power schedules** checks wake-up and shutdown assignments every five minutes by default. Configure the actual action times on each group's **Power schedules** tab. **Run Now** evaluates due assignments without forcing future ones. See Device groups.


**Task dialog / Run now / Close**

Opening a task shows its schedule settings and recent run results. Run now queues a run using saved settings, without saving pending scheduling edits, and is unavailable while a run is queued or running. Save Changes persists Automatic scheduling and Schedule; enabling scheduling requires a selected schedule. Close discards unsaved dialog edits and does not cancel an already queued run. Creating a New schedule is a separate saved operation.

## Permissions

Administrator access is required.
