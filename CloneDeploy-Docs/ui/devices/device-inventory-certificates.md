# Certificates

Inspect certificate information reported by the Windows agent. This page does not issue, revoke or install certificates.

**Expiring soon / Expired**

Windows Server devices show two clickable cards above the inventory. Server detection uses the Windows platform and an operating-system caption containing “server”, matching the dashboard.

The cards include only certificates reported from the Local Computer Personal store (`LocalMachine\My`). **Expiring soon** includes certificates that expire within the next 30 days but have not expired. **Expired** includes certificates whose expiration time has been reached. Certificates without an expiration date are excluded. Counts use the current time when the tab loads and the reported inventory, independently of the grid search.

Select a card to open a searchable, paginated list showing subject, friendly name, issuer, expiration date and thumbprint, initially ordered by expiration. Select **Close** to return to inventory. Expiration dates display in local time.

A certificate in inventory may no longer be used by a service. These cards identify certificates to review, not confirmed service failures. The full inventory grid continues to show all reported stores for all devices.

<div class="ui-controls-spacer"></div>

**Subject**

The identity to which the certificate was issued.

**Issuer**

The authority that issued it.

**Store**

The certificate store reported by the endpoint.

**Friendly name**

The display name recorded for the certificate, when available.

**Thumbprint**

The fingerprint identifying the certificate.

**Serial**

The serial number assigned by the issuer.

**Valid from / Expires**

The certificate validity period, displayed in local time. An unavailable date appears as a dash.

**Search**

Match certificate identity, store, friendly name, serial number, thumbprint or displayed date information.

**Column filters and paging**

Use the available column filters to narrow the loaded records, and the pager to browse them. Filtering does not request a fresh inventory collection.

## Permissions

Device View is required to open the device.
