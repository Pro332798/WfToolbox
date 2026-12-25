$ErrorActionPreference = 'Stop'
if ($env:GITHUB_REPOSITORY -ne 'Pro332798/WfToolbox' -or !$env:GH_TOKEN) { throw 'Only run in the fork release workflow.' }
$tag = $env:OPENWF_TAG
if ($tag -notmatch '^openwf-v([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)$') { throw 'Invalid release tag.' }
$version = [Version]$Matches[1]
$headers = @{ Authorization = "Bearer $env:GH_TOKEN"; 'User-Agent' = 'WfToolbox-OpenWF-release' }
$release = Invoke-RestMethod "https://api.github.com/repos/Pro332798/WfToolbox/releases/tags/$tag" -Headers $headers
$asset = "WfToolbox-OpenWF-v$version-win-x64.zip"
if ($release.draft -or $release.prerelease -or $release.tag_name -ne $tag -or $asset -notin $release.assets.name) { throw 'Stable release package is not published.' }
git fetch origin main
if ($LASTEXITCODE -ne 0) { throw 'Fetch failed.' }
git checkout -B openwf-release-index origin/main
if ($LASTEXITCODE -ne 0) { throw 'Checkout failed.' }
if (Test-Path openwf-release.json) {
    $existing = @(Get-Content openwf-release.json -Raw | ConvertFrom-Json)
    if ($existing.Count -and [Version]($existing[0].tag_name -replace '^openwf-v','') -gt $version) {
        Write-Output 'A newer release is already indexed.'
        exit 0
    }
}
$entry = [ordered]@{
    tag_name = $tag; draft = $false; prerelease = $false
    html_url = $release.html_url; body = $release.body
    assets = @(@{ name = $asset })
}
ConvertTo-Json -InputObject @($entry) -Depth 5 | Set-Content openwf-release.json -Encoding utf8NoBOM
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
git add openwf-release.json
git diff --cached --quiet
if ($LASTEXITCODE -eq 0) { exit 0 }
git commit -m "Update OpenWF release index to $version"
if ($LASTEXITCODE -ne 0) { throw 'Index commit failed.' }
git push origin HEAD:main
if ($LASTEXITCODE -ne 0) { throw 'Index push failed. Rerun after reviewing remote changes.' }
