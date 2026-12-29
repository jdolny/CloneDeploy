# CloneDeploy CVE mappings

The server embeds **catalog.json** at build time. Edit it here, rebuild the server and run **Update vulnerability database**. Inventory stays local. Updates to this file ship with the server. There is no separate mapping service or updater.

## Sources and coverage

The Windows rules adapt selected names, publishers, identifiers and release patterns from [Stackurity](https://github.com/stackurity/stackurity/blob/ae713728913825c55b09381eef92552e064b1b91/internal/winprograms/catalogue.json) and [OffSeq Threat Finder](https://github.com/offseq/threat-finder/blob/2b323ce543b87a9d1e734ad05eb9ca4b4156a87a/src/cpe.rs). See the [license notices](../CloneDeploy-Server/THIRD-PARTY-NOTICES.txt). Both projects cover some of the same apps. Multiple names for one product can share a rule.

CloneDeploy evaluates NVD application criteria. The separate Windows patch evaluator reads Microsoft security updates directly. Ubuntu and Debian source packages use release-specific OSV ranges. RHEL and Rocky Linux use DNF update evidence. These checks run outside the catalog and require fresh Linux inventory. The mapping catalog does not import upstream custom or Mozilla advisories. Some products, including VLC, VirtualBox and KeePass, have incomplete advisory coverage. An identified product with no findings may still have outstanding vulnerabilities.

- Keep WebView2, Office suites, Oracle Java and Temurin out of the new automatic rules until inventory and advisory data distinguish their release lines and patch levels. TeamViewer Host is separate from the desktop app.
- Acrobat and Reader are separate products. [Adobe's track ID](https://www.adobe.com/devnet-docs/acrobatetk/tools/AdminGuide/whatsnewdc.html) distinguishes Continuous (2) and Classic (3) in the last five digits. If multiple rules match the same name and publisher, version patterns must leave exactly one candidate. Unknown tracks require review.
- Zoom Workplace and legacy Zoom Meetings use different identifiers. PostgreSQL on Windows drops the installer revision when comparing the upstream release. Greenshot uses the local NVD vendor identifier **getgreenshot**.

## Adding a definition

Copy a similar entry and use a unique **id**. For example, this definition would identify a fictional desktop application.

~~~json
{
  "id": "example-editor",
  "platform": "Windows",
  "name": "Example Editor",
  "publisher": "Example Software",
  "products": ["example:editor"]
}
~~~

- Choose **Windows**, **macOS** or **Linux**. Supply a name and publisher together or an exact **packageId**. Windows Store packages require a package ID rule. Linux package IDs are case sensitive. The current catalog has no distribution-specific Linux rules.
- Name, publisher and version patterns use case-insensitive .NET nonbacktracking regular expressions. Patterns match the entire field. Escape backslashes in JSON. Check components and similarly named products as negative cases.
- Use **products** for one or more raw NVD vendor/product pairs, including CPE escapes. Confirm aliases represent the same edition and release line. The evaluator checks available aliases and keeps the strongest match per CVE. Use **skip** with an explanation instead of products for an intentional exclusion.
- By default, the evaluator compares the inventoried version. To extract a numeric release, set **version.source** to **name** or **version** and provide **version.pattern** with a named **version** capture. See the runtime and 7-Zip entries. **minimumMajor** can restrict a product generation.
- Manual choices take precedence. Ambiguity, missing targets, incompatible publishers and invalid version extraction require review. Without a matching definition the existing name and vendor checks apply.

Run **dotnet run --project Tests/Vulnerabilities -c Release** from the repository root. Add positive and negative cases for new rules. [Compare coverage](../Tests/MappingComparison/README.md) against a local inventory before release. Review CVE applicability separately from product identification.
