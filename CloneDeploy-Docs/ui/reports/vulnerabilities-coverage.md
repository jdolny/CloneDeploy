# Software coverage

Select **Only unassessed or partially assessed software** to review incomplete coverage. Unsupported version formats remain unassessed.

Filter by software, publisher, platform or matching status. Matched and mapped entries have an automatic or administrator-selected product. Partial means that some criteria such as complex platform conditions or nonnumeric version ranges could not be assessed. A missing finding does not establish that an application is secure.

## Identification

Select a value in the **Identification** column to see the reported name, version, publisher, package ID, catalog product and reason for the decision. Product identification and the confidence of a specific CVE match are separate. A matched name does not establish a verified version.

- **Manual** means an administrator saved a mapping or exclusion. The dialog also shows the automatic decision without changing that setting.
- **Local catalog** identifies the matching CloneDeploy definition. A definition may cover several vendor identifiers for the same product. The evaluator counts each CVE once. An administrator mapping restricts evaluation to the selected identifier.
- **Windows component** identifies .NET Framework runtimes and enabled optional features. Application version matching skips these rows. Open **Windows patch diagnostics** to review Windows and .NET Framework patch checks.
- **Catalog exclusion** means a local definition skips an ambiguous entry. Administrators can override it. Windows Store packages are evaluated separately from registry entries.
- Some definitions extract a release from a display name or remove zero padding from an installer version. For example, the .NET Runtime installer version can differ from the runtime version in the name. Identification and the matching advisory preview show the comparison version. Raw inventory is preserved. A manual mapping to a different product uses the original inventory version.
- **Name and vendor** and **Package ID** indicate a direct product match.
- **Name cleanup** indicates that removing an architecture, release year or trailing version label produced a unique product and publisher match. A more specific match takes precedence.
- **Needs review** can indicate multiple products, an unfamiliar publisher, a component of a larger product or a version conflict.
- **Unmatched** means no product was identified. **Pending** means an evaluation with identification details has not yet completed.

## Review software mapping

Administrators can select **Review** to see the saved setting and the number of active devices affected across all versions with the same reported name, publisher, platform and package ID. Each device counts once. A saved change appears here immediately. The coverage grid and vulnerability totals update at the next evaluation.

Check the **Package ID** when similar names appear. Windows Store entries use the package family name. For example, Microsoft.Windows.Photos and Microsoft.OneDrive.Photos are separate applications. The Windows registry entry ODPhotosOneDriveSetup.exe belongs to OneDrive Photos.

**Suggested products** lists close name matches and the saved product. Check the vendor and **Why shown** before selecting a product. A missing or different publisher can prevent automatic matching.

Use **Search vendor or product** to look up other applications from the downloaded advisory catalog. Enter one or more words, such as Mozilla Firefox. Use **Previous** and **Next** to browse results. Clear the search to return to suggestions.

Compare the latest NVD publication date, an example affected range from that advisory and the number of distinct CVEs for each product. Search for names like **Notepad++** with ordinary plus signs. **NVD product records** opens the official dictionary results in JSON. An older identifier may have no current dictionary entries.

Select **View** in the CVEs column to compare all recorded ranges with the installed version and platform. When a direct match exists, use **Only show CVEs with a direct version match** to narrow the list. Use **Show more CVEs** to expand it. Select a CVE to read its NVD advisory. **In range** counts direct version matches only. A match assumes you chose the correct product. **No direct match** can mean the product is patched, the version cannot be compared or the advisory requires additional conditions. Neither result proves product identity.

Previews use the local catalog. Run **Update vulnerability database** after upgrading to build the preview index. The first run refreshes older NVD feeds to obtain publication dates. Viewing a preview leaves mappings and scheduled evaluation results unchanged.

Choose **Select** beside the correct product, then **Confirm mapping**. This links the product to the installed software. Version and platform checks still apply. Use **Cancel** to leave without changes.

**Exclude** asks for confirmation before skipping this software in future evaluations. Choose **Restore automatic** to remove a saved mapping or exclusion and let CloneDeploy match the software again.
