# Log Viewer

View recent application logs for the server process handling your web session. Administrator access is required and is checked on each refresh.

The console uses the same layout as PXE Proxy Live Activity. It refreshes every second, displays UTC timestamps, and highlights warnings in yellow and errors/fatal events in red. Exception details appear beneath their message.

**Pause / Resume** stops or resumes updates to your view. Logging continues while paused.

**Clear** hides entries already received from this view, including those received while paused. It does not delete server log files or affect another administrator's view.

**Auto-scroll** follows the newest displayed entries. Turn it off to read earlier entries.

The viewer retains the latest 500 events since server logging started. Each displayed event is limited to about 8,000 characters. It follows the configured server logging levels; it does not enable additional verbose logging. Older entries and logs from previous server runs must be read from the server's log files. Early bootstrap errors before application logging starts are not included.

The live buffer resets when the server process restarts. In a multi-instance deployment, this viewer shows only the instance handling this session. If the server is down, use its log files directly.
