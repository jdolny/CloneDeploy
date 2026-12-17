#requires -Version 7.4
[CmdletBinding()]
param(
    [string]$SigningDll = 'C:\Microsoft Trusted Signing\Microsoft.Trusted.Signing.Client\bin\x64\Azure.CodeSigning.Dlib.dll',
    [string]$SigningProfile = 'C:\Microsoft Trusted Signing\profile.json',
    [switch]$SkipSigning,
    [switch]$Interactive,
    [version]$Version,
    [ValidateSet('x64','arm64')][string[]]$Architecture = @('x64','arm64')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repo 'CloneDeploy-Agent.Linux'
$output = Join-Path $repo 'artifacts/linux-agent'
[xml]$props = Get-Content "$project/AgentVersion.props" -Raw
if (!$Version) { $Version = [version][string]$props.Project.PropertyGroup.Version }
if ($Version.Major -ne 2 -or $Version.Minor -ne 0 -or $Version.Build -lt 1 -or $Version.Build -gt 65534 -or $Version.Revision -gt 0) {
    throw 'Expected Linux version 2.0.N with release number 1 through 65534.'
}
$Version = [version]::new(2, 0, $Version.Build, 0)
$template = [IO.File]::ReadAllText("$project/Packaging/installer.sh").Replace("`r`n","`n").TrimEnd() + "`n"
$line = ($template.Split("`n")).Length

function Write-AgentArchive([string]$Source, [string]$Destination) {
    $file = [IO.File]::Create($Destination)
    $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionLevel]::Optimal)
    $tar = [System.Formats.Tar.TarWriter]::new($gzip)
    try {
        foreach ($item in Get-ChildItem -LiteralPath $Source -Recurse -File | Sort-Object FullName) {
            $name = [IO.Path]::GetRelativePath($Source, $item.FullName).Replace('\','/')
            if ($name -match '(^|/)enrollment\.json$') { throw 'Enrollment cannot be included in a generic installer.' }
            $entry = [System.Formats.Tar.UstarTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile, $name)
            $entry.Mode = if ($name -eq 'CloneDeploy-Agent.Linux') { 493 } else { 420 }
            $entry.ModificationTime = [DateTimeOffset]::UnixEpoch
            $stream = $item.OpenRead()
            try {
                $entry.DataStream = $stream
                $tar.WriteEntry($entry)
            } finally { $stream.Dispose() }
        }
    } finally { $tar.Dispose(); $gzip.Dispose(); $file.Dispose() }
}

$work = Join-Path $output ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    if (!$SkipSigning) {
        $sdk = Split-Path (Resolve-Path -LiteralPath $SigningDll).Path -Parent
        $profile = (Resolve-Path -LiteralPath $SigningProfile).Path
        $signer = Join-Path $work 'signer'
        & dotnet build "$PSScriptRoot/LinuxSigning/LinuxSigning.csproj" -c Release "-p:SigningDirectory=$sdk" -o $signer
        if ($LASTEXITCODE) { throw 'Linux release signing tool build failed.' }
    }
    foreach ($arch in $Architecture) {
        $publish = Join-Path $work "linux-$arch"
        & dotnet publish "$project/CloneDeploy-Agent.Linux.csproj" -c Release -r "linux-$arch" --self-contained true "-p:Version=$Version" -p:DebugType=None -o $publish
        if ($LASTEXITCODE) { throw "Publish failed for linux-$arch." }
        $unit = "$publish/Packaging/clonedeploy-agent.service"
        [IO.File]::WriteAllText($unit, [IO.File]::ReadAllText($unit).Replace("`r`n","`n"))
        $payload = "$work/payload.tar.gz"
        Write-AgentArchive $publish $payload
        $hash = (Get-FileHash $payload -Algorithm SHA256).Hash.ToLowerInvariant()
        $machine = if ($arch -eq 'x64') { 'x86_64' } else { 'aarch64' }
        $header = $template.Replace('@LINE@', "$line").Replace('@SHA256@', $hash).Replace('@MACHINE@', $machine).Replace('@ARCH@', $arch).Replace('@VERSION@', "$version")
        $name = "CloneDeploy-Agent-Linux-$arch.run"
        $run = "$work/$name"
        [IO.File]::WriteAllText($run, $header)
        $target = [IO.File]::Open($run, 'Append')
        $source = [IO.File]::OpenRead($payload)
        try { $source.CopyTo($target) } finally { $source.Dispose(); $target.Dispose() }
        if (!$IsWindows) { [IO.File]::SetUnixFileMode($run, 493) }
    }
    if (!$SkipSigning) {
        $mode = if ($Interactive) { 'interactive' } else { 'sign' }
        $packages = @(Get-ChildItem -LiteralPath $work -File -Filter '*.run' | ForEach-Object FullName)
        & dotnet "$signer/LinuxSigning.dll" $mode $profile "$Version" @packages
        if ($LASTEXITCODE) { throw 'Microsoft signing or verification failed for Linux.' }
    }
    $destination = if ($SkipSigning) { "$output/unsigned" } else { "$output/signed" }
    [void][IO.Directory]::CreateDirectory($destination)
    Get-ChildItem -LiteralPath $work -File -Filter '*.run*' | Move-Item -Destination $destination -Force
    Write-Host "Linux agent $version built in $destination"
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
