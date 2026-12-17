param(
    [Parameter(Mandatory=$true)][string]$Package,
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedHash,
    [Parameter(Mandatory=$true)][string]$TargetVersion,
    [Parameter(Mandatory=$true)][string]$PublisherPath,
    [Parameter(Mandatory=$true)][string]$LogDirectory
)
$ErrorActionPreference = 'Stop'
$portalSessions = [Collections.Generic.HashSet[int]]::new()
$result = @{ TargetVersion = $TargetVersion; PackageHash = $ExpectedHash; ExitCode = -1; CompletedAtUtc = $null; RebootRequired = $false; Error = $null }
$result.PortalUpdates = @()

function Stop-InstalledPortals {
    $path = Join-Path (Split-Path -Parent $PublisherPath) 'UI\CloneDeploy-Agent.UI.exe'
    foreach ($portal in [Diagnostics.Process]::GetProcessesByName('CloneDeploy-Agent.UI')) {
        try {
            # Keep the process handle open through path validation and shutdown to prevent PID reuse.
            $null = $portal.Handle
            if ($portal.SessionId -le 0 -or $portal.MainModule.FileName -ine $path) { continue }
            $session = $portal.SessionId
            $null = $portalSessions.Add($session)
            $signal = $null
            try {
                if ([Threading.EventWaitHandle]::TryOpenExisting("Global\CloneDeploy-Portal-Update-$($portal.Id)", [ref]$signal)) {
                    $null = $signal.Set()
                    $null = $portal.WaitForExit(5000)
                }
            } catch { $result.PortalUpdates += "Session $session close signal failed: $_" }
            finally { if ($signal) { $signal.Dispose() } }
            if (!$portal.HasExited) {
                $portal.Kill()
                if (!$portal.WaitForExit(5000)) { throw 'Portal did not exit.' }
                $result.PortalUpdates += "Session $session forced exit"
            } else { $result.PortalUpdates += "Session $session closed" }
        } catch { $result.PortalUpdates += "Portal $($portal.Id) shutdown failed: $_" }
        finally { $portal.Dispose() }
    }
}

try {
    . (Join-Path $PSScriptRoot 'Verify-AgentPublisher.ps1')
    $profile = Get-AgentSigningProfile $PublisherPath
    Assert-AgentPublisher $Package $profile
    if ((Get-FileHash -LiteralPath $Package -Algorithm SHA256).Hash -ne $ExpectedHash) { throw 'Agent update hash verification failed.' }
    $log = Join-Path $LogDirectory 'install.log'
    # This process lives outside the agent and its install directory. MSI owns stop/start and rollback.
    # Keep Restart Manager enabled for any instances opened during the upgrade.
    Stop-InstalledPortals
    $arguments = '/i "' + $Package + '" /qn /norestart REBOOT=ReallySuppress MSIRMSHUTDOWN=0 MSIDISABLERMRESTART=0 /L*v "' + $log + '"'
    $msi = Start-Process -FilePath (Join-Path $env:WINDIR 'System32\msiexec.exe') -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    $result.ExitCode = $msi.ExitCode
    $result.RebootRequired = $msi.ExitCode -eq 3010
    if ($msi.ExitCode -eq 0 -or $msi.ExitCode -eq 3010) {
        $cooldown = Join-Path $LogDirectory ('retry-after-' + $ExpectedHash.ToUpperInvariant() + '.txt')
        if (Test-Path -LiteralPath $cooldown) { Remove-Item -LiteralPath $cooldown -Force }
    }
} catch { $result.Error = $_.Exception.Message }
finally {
    # Also restore service availability after a failed installation/rollback.
    try { Start-Service -Name 'CloneDeployAgent' -ErrorAction Stop } catch { }
    foreach ($session in $portalSessions) {
        try {
            $output = & $PublisherPath --restore-portal $session 2>&1
            if ($LASTEXITCODE -ne 0) { throw "Exit $LASTEXITCODE $output" }
            $result.PortalUpdates += "Session $session launched"
        } catch { $result.PortalUpdates += "Session $session restore failed: $_" }
    }
    $result.CompletedAtUtc = [DateTime]::UtcNow.ToString('O')
    # Diagnostics must not prevent service recovery, including when this file is locked.
    try { $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LogDirectory 'update-result.json') -Encoding UTF8 }
    catch { Write-Warning ('Could not record update result: ' + $_.Exception.Message) }
}
exit $result.ExitCode
