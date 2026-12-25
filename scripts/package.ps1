param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$Zip)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $Directory).Path
if (Test-Path "$root/config") { throw 'Personal settings in package' }
if (Test-Path "$root/config-openwf") { throw 'OpenWF personal settings in package' }
if (Get-ChildItem $root -Recurse -File -Filter 'WfToolboxOpenWF.bridge.pluto') { throw 'Private runtime bridge in package' }
Get-ChildItem $root -Recurse -File | Where-Object Name -ne 'wf-files.txt' |
    ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\','/') } |
    Set-Content "$root/wf-files.txt" -Encoding utf8NoBOM
[IO.Compression.ZipFile]::CreateFromDirectory($root, $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Zip))
