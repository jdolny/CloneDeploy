# Managed Credentials

Store reusable credentials for authorized operations such as domain join, Run As, directory synchronization and SMB access. Referencing a credential does not grant the account permissions on the remote system.

<div class="ui-controls-spacer"></div>

**Search and manage**

Search the credential list and open an entry to edit it.

**New managed credential**

Opens the credential dialog.

**Delete / Delete selected**

Requests deletion after confirmation. Remove dependent configuration first when the app reports references.

**Credential editor**

Provide credentials for the intended operation and account scope.

**Name**

Descriptive name displayed in credential pickers.

**Username**

Account name in the format expected by the destination, such as a domain-qualified account.

**Password**

Secret for the account. Existing passwords are not displayed; leave the password blank while editing to retain the saved secret.

**Create / Save**

Stores the credential for subsequent authorized operations.

**Cancel**

Discards edits.

## Credential type

Choose the type when creating a credential. Its type stays fixed after creation. Existing entries use **Username / Password**. Only credentials of this type appear in the normal account pickers.

- **SNMP v2c** uses a **Community string** for read-only access.
- **SNMP v3** uses a **Username** of up to 32 UTF-8 bytes. Choose **Authentication protocol** (SHA-256, SHA-1 or None) and **Privacy protocol** (AES-128 or None). Privacy requires authentication. Use SHA-256 and AES-128 when supported by the device.

Enter an **Authentication password** and **Privacy password** for the selected protocols. Each enabled passphrase requires 8 to 255 characters. Leave secret fields blank when editing to keep the saved values. Disabling authentication or privacy removes the corresponding saved secret.

Assign the credential in [Network Targets](../monitoring/targets.md). Changing a saved secret applies to subsequent polls for all targets using it. Remove target references before deleting a credential. A designated probe receives the secrets needed for its assigned polls, so only select trusted devices.

## Permissions

Administrator access is required.
