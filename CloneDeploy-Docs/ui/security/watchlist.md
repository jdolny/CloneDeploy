# Watchlist

Select **Watchlist** in the upper right of any **Threat intelligence** tab to view the shared list. Administrators can change it. Each change takes effect immediately. Select **Close** to return to the current tab.

Administrators can type a vendor name to see suggestions from the local CVE catalog, threat feeds and software inventory. Enter or select a vendor, then type in **Product (optional)** to search that vendor's products. Changing the vendor clears the previous product. Leave **Product** empty to follow the entire vendor. You can also type a name absent from the suggestions. Select **Follow** to save. Names ignore case, spaces and punctuation. Use **Unfollow** to remove a manual watch. The automatic list comes from identified products in current software inventory. With Monitoring View, administrators can also review suggestions from enabled network targets with matching SNMP check revisions. A recognized system description can suggest a product. An enterprise object identifier can suggest a vendor. Select **Follow** to accept. No network device is automatically declared vulnerable.

For example, a FortiGate description can suggest Fortinet FortiOS. A Cisco enterprise identifier alone suggests a vendor watch. A generic switch label is insufficient. Check the suggested product and the evidence from the target before following. Watches apply across the organization.

Return to **Threat advisories** and select **Watched**. Select **All tracked** to include older KEV entries. A product can be automatically followed even after removing its manual watch.
