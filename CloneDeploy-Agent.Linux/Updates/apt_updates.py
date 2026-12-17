"""Read trusted APT candidates and commit a checked python-apt transaction."""
import json
import sys

import apt
import apt_pkg


def security(package):
    # A later normal candidate can supersede an earlier security fix.
    known = False
    for version in package.versions:
        if apt_pkg.version_compare(version.version, package.installed.version) <= 0:
            continue
        if apt_pkg.version_compare(version.version, package.candidate.version) > 0:
            continue
        for source in version.origins:
            if not source.trusted:
                continue
            if source.origin in ("Ubuntu", "Debian", "UbuntuESM", "UbuntuESMApps"):
                known = True
                if source.archive.endswith("-security") or source.label == "Debian-Security":
                    return True
    return False if known else None


def main():
    command, selected, excluded = sys.argv[1:]
    targets = set(selected.split(","))
    blocked = set(excluded.split(","))
    apt_pkg.config.set("DPkg::Options::", "--force-confdef")
    apt_pkg.config.set("DPkg::Options::", "--force-confold")
    cache = apt.Cache()
    if not cache or cache.broken_count:
        raise RuntimeError("APT cache unavailable or broken")
    upgrades = [p for p in cache if p.is_installed and p.is_upgradable and p.candidate
                and apt_pkg.version_compare(p.candidate.version, p.installed.version) > 0]
    if command == "Scan":
        print(json.dumps([dict(Name=p.shortname, Architecture=p.installed.architecture,
                               Installed=p.installed.version, Available=p.candidate.version,
                               Security=security(p)) for p in upgrades]))
        return
    if command not in ("All", "Security", "Selected"):
        raise ValueError("Invalid update operation")
    with cache.actiongroup():
        for pkg in upgrades:
            if pkg.shortname in blocked or pkg._pkg.selected_state == apt_pkg.SELSTATE_HOLD:
                continue
            if command == "Selected" and pkg.shortname not in targets:
                continue
            if command == "Security" and security(pkg) is not True:
                continue
            pkg.mark_install(auto_fix=False, auto_inst=True, from_user=False)
    if cache.broken_count:
        raise RuntimeError("Unresolved dependencies")
    for pkg in cache.get_changes():
        if (pkg.marked_delete or pkg.marked_downgrade or pkg.shortname in blocked
                or pkg._pkg.selected_state == apt_pkg.SELSTATE_HOLD
                or not any(o.trusted for o in pkg.candidate.origins)):
            raise RuntimeError("Unsafe package transaction")
    if cache.get_changes() and not cache.commit():
        raise RuntimeError("APT commit failed")


if __name__ == "__main__":
    main()
