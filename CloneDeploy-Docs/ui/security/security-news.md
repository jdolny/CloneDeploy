# Security news

Open **Security > Threat intelligence > Security news** to browse individual articles, newest first. **Status** defaults to **Open**. Choose **Acknowledged** to review stories already acknowledged or **All** to see both statuses.

**Priority** defaults to **Major and Emerging**. Choose **All** to include routine news, or select **Major**, **Emerging** or **News** to see only articles with that label. You can combine priority with search, status and watchlist filters.

On any **Threat intelligence** tab, administrators can select the arrow next to **Watchlist** and choose **News feed settings**. The settings apply to **Security news** and **Emerging threats**. Choose publishers and set **Retention in days** from 7 to 90 (default 30). Select **Save settings** to apply changes or **Cancel** to discard them.

Review publisher terms before enabling optional sources. The server reads feed entries only and stores short plain-text excerpts. Disabling a source hides its articles and the next collection removes them.

**Update security news** runs hourly in Task Scheduler and can be disabled independently. Failed feeds keep recent articles until they age out. Review task history and each feed's last successful check.

Administrators can select **Major security news in daily and weekly digests** in account options under **Email Notifications > Digests** and enable daily or weekly delivery. This option is off by default and works independently of threat intelligence and urgent alerts. Only open stories that first reached major priority during the digest window qualify.

## Review an article

Select a headline to open **Related coverage**. Follow the source link to read the original article. **Matching devices** lists confirmed CVE matches from the vulnerability evaluation. Select **Close** to return to the list.

Administrators can select **Acknowledge for everyone** to hide the story from the open list and future digests. This applies to related articles grouped under **Emerging threats**. To undo it, filter by **Acknowledged** and select **Reopen**.
