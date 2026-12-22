# Interface bandwidth

Open a network device and select **Performance > Bandwidth**. This tab appears when **Monitor bandwidth** is enabled on at least one [interface](target-interfaces.md). The dashboard port link and **View bandwidth** in the interface dialog place the selected interface first.

Each graph shows inbound and outbound traffic from the interface's perspective. **Current** shows the latest available rates. **Average** uses the samples in the selected range, and **Peak** is the highest individual reading in each direction. Hover over the graph for local times and rates. Longer ranges group samples into averages.

**Link speed** is the reported speed. **Utilization** uses the higher of the inbound and outbound percentages. Each direction uses its configured capacity or the link speed if no capacity was set.

Choose **1h**, **6h**, **24h**, **7d** or **30d**. The page checks for new readings every 30 seconds while open. The interface polling interval determines when new readings arrive. Computing a rate takes two valid counter readings. Gaps can follow a counter reset, link change or missed poll.

Enable **Record bandwidth history** to keep readings for 30 days. **Live only** shows up to 360 recent readings observed while the tab is open. Leaving the tab discards these temporary points.
