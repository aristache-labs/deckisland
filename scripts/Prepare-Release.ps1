# Turns the pending changesets (.changeset/*.md) into releases/<next version>.md, then lets Changesets bump package.json.
# Changesets decides the version (package.json) and collects what changed; releases/<version>.md stays what Publish-Release.ps1 and
# Update-ReleaseNotes.ps1 read (ReleaseNotes.ps1). Run it on the branch you release from, review the notes file, then run Publish-Release.ps1.
#
# A changeset is made with `npx changeset`, or by hand: .changeset/<name>.md
#   ---
#   "deckisland": minor        (major, minor or patch)
#   ---
#   The English text of the change.
#
#   zh-CN: 这一项改动的中文说明。
#
# minor and major go under New, patch under Improvements; every changeset needs its zh-CN line. -DryRun writes the notes to -Out
# (default: next to the script's temp folder) and changes nothing else.
[CmdletBinding()]
param([switch]$DryRun, [string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$package = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $root 'package.json') | ConvertFrom-Json
if ($package.version -notmatch '^(\d+)\.(\d+)\.(\d+)$') { throw "package.json version '$($package.version)' is not x.y.z; pre-releases are not handled here." }
$major, $minor, $patch = [int]$Matches[1], [int]$Matches[2], [int]$Matches[3]

$rank = @{ patch = 1; minor = 2; major = 3 }
$entries = foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root '.changeset') -Filter '*.md' | Where-Object Name -ne 'README.md') {
    $text = (Get-Content -Raw -Encoding utf8 -LiteralPath $file.FullName) -replace "`r`n", "`n"
    if ($text -notmatch '(?s)^---\n(.*?)\n---\n(.*)$') { throw "$($file.Name) has no front matter." }
    $front, $body = $Matches[1], $Matches[2].Trim()
    if ($front -notmatch "(?m)^[`"']?$([regex]::Escape($package.name))[`"']?\s*:\s*(major|minor|patch)\s*$") { throw "$($file.Name) does not give major, minor or patch for $($package.name)." }
    $bump = $Matches[1]
    if ($body -notmatch '(?s)^(.*?)\n\s*zh-CN:\s*(.+)$') { throw "$($file.Name) needs an English paragraph, a blank line and a 'zh-CN:' line." }
    $en = ($Matches[1] -replace '\s*\n\s*', ' ').Trim(); $zh = ($Matches[2] -replace '\s*\n\s*', ' ').Trim()
    if (!$en -or !$zh) { throw "$($file.Name) has an empty English or Chinese text." }
    [pscustomobject]@{ Bump = $bump; En = $en; Zh = $zh }
}
if (!$entries) { throw 'No changesets to release. Add one with: npx changeset' }

$top = ($entries | ForEach-Object { $rank[$_.Bump] } | Measure-Object -Maximum).Maximum
$next = switch ($top) { 3 { "$($major + 1).0.0" } 2 { "$major.$($minor + 1).0" } default { "$major.$minor.$($patch + 1)" } }

function Section([string]$title, $items, [string]$lang) {
    if (!$items) { return @() }
    @($title) + @($items | ForEach-Object { "- $($_.$lang)" }) + @('')
}
$new = @($entries | Where-Object { $rank[$_.Bump] -ge 2 }); $improved = @($entries | Where-Object { $rank[$_.Bump] -lt 2 })
$lines = @('<!-- lang: en-US -->') + (Section 'New' $new 'En') + (Section 'Improvements' $improved 'En') +
         @('<!-- lang: zh-CN -->') + (Section '新功能' $new 'Zh') + (Section '改进' $improved 'Zh')
$notes = ($lines -join "`n").TrimEnd() + "`n"

if ($DryRun) {
    if (!$Out) { $Out = Join-Path ([IO.Path]::GetTempPath()) "DeckIsland-$next-notes.md" }
    [IO.File]::WriteAllText($Out, $notes, [Text.UTF8Encoding]::new($false))
    Write-Output "Dry run: version $next, notes written to $Out"
    return
}
$target = Join-Path $root "releases/$next.md"
if (Test-Path -LiteralPath $target) { throw "releases/$next.md already exists; move it aside or remove it first." }
Push-Location $root
try {
    npx --no-install changeset version
    if ($LASTEXITCODE -ne 0) { throw 'changeset version failed.' }
    $now = (Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $root 'package.json') | ConvertFrom-Json).version
    if ($now -ne $next) { throw "Changesets bumped package.json to $now, not $next; releases/$next.md was not written." }
    [IO.File]::WriteAllText($target, $notes, [Text.UTF8Encoding]::new($false))
    Write-Output "Prepared ${next}: releases/${next}.md written and package.json bumped. Review the notes, then: scripts/Publish-Release.ps1"
}
finally { Pop-Location }
