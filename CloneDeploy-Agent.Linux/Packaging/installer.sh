#!/bin/bash
set -euo pipefail
export PATH=/usr/sbin:/usr/bin:/sbin:/bin
umask 077

die() { echo "CloneDeploy: $*" >&2; exit 1; }
app=/opt/clonedeploy
state=/var/lib/clonedeploy
service=clonedeploy-agent.service
unit=/etc/systemd/system/$service
binary=CloneDeploy-Agent.Linux
mode=${1:---install}
[[ $# -le 1 ]] || die "Expected at most one option."
case "$mode" in
    --install|--repair|--update|--verify|--uninstall|--purge) ;;
    *) die "Usage: $0 [--install|--repair|--update|--verify|--uninstall|--purge]" ;;
esac

self=$(readlink -f -- "$0")
payload() { tail -n +@LINE@ -- "$self"; }
check() {
    [[ ${1%% *} == '@SHA256@' ]] || die "Payload verification failed."
}
if [[ $mode == --verify ]]; then
    digest=$(payload | sha256sum)
    check "$digest"
    echo "CloneDeploy Linux @VERSION@ (@ARCH@) payload verified."
    exit 0
fi

[[ $(uname -s) == Linux && $(uname -m) == @MACHINE@ ]] || die "Requires Linux @ARCH@."
[[ $EUID == 0 ]] || die "Run as root."
[[ -d /run/systemd/system ]] || die "Requires systemd."
exec 9>/run/clonedeploy-agent-install.lock
flock -n 9 || die "Another installer is running."
for path in "$app" "$state" "$unit"; do
    [[ ! -L $path ]] || die "Refusing symlink $path."
done
if [[ -e $app && ! -f $app/$binary && ! -f $app/.clonedeploy-agent ]]; then
    die "Unrecognized installation directory $app."
fi
if [[ -e $unit ]]; then
    # A manual deployment from a Windows checkout may have CRLF endings.
    tr -d '\r' < "$unit" | grep -Fxq "ExecStart=$app/$binary" || die "Unrecognized service unit."
fi

if [[ $mode == --update ]]; then
    "$app/$binary" --verify-upgrade "$self"
    mode=--repair
fi

if [[ $mode == --uninstall || $mode == --purge ]]; then
    if [[ -f $unit ]]; then
        systemctl disable --now "$service"
        rm -f -- "$unit"
    fi
    systemctl daemon-reload
    rm -rf -- "$app"
    if [[ $mode == --purge ]]; then
        rm -rf -- "$state"
    fi
    echo "CloneDeploy agent removed."
    exit 0
fi

config=${self%/*}/enrollment.json
fresh=false
if [[ ! -f $state/configuration.json ]]; then
    [[ $mode != --repair ]] || die "No saved configuration to repair."
    [[ -f $config && ! -L $config ]] || die "Place enrollment.json next to the installer."
    fresh=true
fi

[[ -d /opt ]] || install -d -m 0755 /opt
work=$(mktemp -d /opt/.clonedeploy.XXXXXXXX)
rollback=false
active=false
enabled=false
cleanup() {
    local code=$?
    trap - EXIT
    set +e
    if $rollback; then
        echo "Installation failed. Restoring previous installation." >&2
        systemctl stop "$service"
        if ! $enabled; then systemctl disable "$service"; fi
        if [[ ! -d $work/new ]]; then rm -rf -- "$app"; fi
        if [[ -d $work/old ]]; then
            mv -- "$work/old" "$app" || die "Recover previous installation from $work/old."
        fi
        if [[ -f $work/unit ]]; then
            cp -p -- "$work/unit" "$unit" || die "Recover service file from $work/unit."
        else
            rm -f -- "$unit"
        fi
        systemctl daemon-reload
        if $active; then systemctl start "$service"; fi
    fi
    rm -rf -- "$work"
    exit "$code"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
payload > "$work/payload"
digest=$(sha256sum "$work/payload")
check "$digest"
mkdir "$work/new"
tar -xzf "$work/payload" --no-same-owner -C "$work/new"
chmod 0755 "$work/new" "$work/new/$binary"
echo '@VERSION@' > "$work/new/.clonedeploy-agent"
[[ -f $work/new/Packaging/$service ]] || die "Missing service unit."
if [[ -f $unit ]]; then cp -p -- "$unit" "$work/unit"; fi
if systemctl is-active --quiet "$service"; then active=true; fi
if systemctl is-enabled --quiet "$service"; then enabled=true; fi
if $active || [[ -f $unit ]]; then systemctl stop "$service"; fi
rollback=true
if [[ -d $app ]]; then mv -- "$app" "$work/old"; fi
mv -- "$work/new" "$app"
if $fresh; then
    "$app/$binary" --configure "$config"
else
    "$app/$binary" --status
fi
install -m 0644 "$app/Packaging/$service" "$unit"
systemctl daemon-reload
systemctl enable --now "$service"
systemctl is-active --quiet "$service"
rollback=false
echo "CloneDeploy Linux agent @VERSION@ installed."
exit 0
