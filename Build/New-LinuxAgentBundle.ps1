#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('x64','arm64')][string]$Architecture,
    [Parameter(Mandatory)][string]$EnrollmentFile,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference = 'Stop'
$release = Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts/linux-agent/signed'
$name = "CloneDeploy-Agent-Linux-$Architecture.run"
& dotnet run --project (Join-Path $PSScriptRoot '../CloneDeploy-Agent.Linux') -c Release -- --verify-installer "$release/$name"
if ($LASTEXITCODE) { throw 'Linux installer publisher verification failed.' }
$enrollment = (Resolve-Path -LiteralPath $EnrollmentFile).Path
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$files = [ordered]@{
    $name = "$release/$name"
    "$name.sig" = "$release/$name.sig"
    'enrollment.json' = $enrollment
}
$options = [IO.FileStreamOptions]@{ Mode = 'CreateNew'; Access = 'Write' }
if (!$IsWindows) { $options.UnixCreateMode = 384 }
$output = [IO.File]::Open($destinationPath, $options)
try {
    $gzip = [IO.Compression.GZipStream]::new($output, [IO.Compression.CompressionLevel]::Optimal)
    $tar = [System.Formats.Tar.TarWriter]::new($gzip)
    try {
        foreach ($item in $files.GetEnumerator()) {
            $entry = [System.Formats.Tar.UstarTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile, $item.Key)
            $entry.Mode = if ($item.Key -eq $name) { 448 } else { 384 } # 0700 / 0600
            $stream = [IO.File]::OpenRead($item.Value)
            try {
                $entry.DataStream = $stream
                $tar.WriteEntry($entry)
            } finally { $stream.Dispose() }
        }
    } finally { $tar.Dispose(); $gzip.Dispose() }
} catch {
    $output.Dispose()
    Remove-Item -LiteralPath $destinationPath -Force
    throw
} finally { $output.Dispose() }
