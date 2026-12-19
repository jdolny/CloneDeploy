# SNMP Templates

Administrators with Monitoring Edit can open **Monitoring > Configuration > SNMP Templates** to manage hardware readings for [network targets](targets.md).

Select **New template** or **Copy template**, enter a unique **Template name**, and configure the [hardware readings](targets.md). Choose **Save template**. Edit the network target to select the saved template. Built-in templates and templates in use cannot be deleted.

Select **Export JSON** to download the template name, format version and hardware settings. Credentials and target assignments are stored separately. On another server select **Import JSON**, choose the exported file, review the fields and save with a unique name. The import accepts version 1 JSON files up to 32 KiB. **Cancel** discards the draft.

Use the [SNMP browser](target-overview.md) to map readings from a device into a template.
