#Requires -Version 7.0
<#
.SYNOPSIS
Builds Stratagym from the last commit, packs the build into a zip and publishes the zip as a
GitHub release.

.DESCRIPTION
    pwsh tools\release.ps1                build, zip and publish the release v<version>
    pwsh tools\release.ps1 -Draft         the same, but the release stays a draft on GitHub
    pwsh tools\release.ps1 -SkipUpload    build and zip only
    pwsh tools\release.ps1 -Notes "..."   a text of your own on top of the release text

What is built is the commit HEAD points to, never the working folder. The script exports that
commit to a temporary folder and builds the copy, so:
  - the release is exactly the commit its tag points to;
  - a file that git does not track cannot get into the build. That is the point of it: nothing
    from the game may be in a build (DECISIONS.md D-001), and the working folder of a developer
    who ran "Import game sounds" has the game's audio in it;
  - the Editor may stay open, and a build that fails leaves nothing behind in the project.
The Library folder is copied along as an import cache; without it Unity imports everything
again, which works and takes longer.

The version is the one of Project Settings > Player (bundleVersion), which the app shows in
Settings > About. The tag is "v" and that version. For a new release raise it, commit and push.

After the build the script removes the folders Unity marks as not to ship, adds LICENSE,
THIRD_PARTY_NOTICES.md and README.md, and stops if the result holds anything that must not be
passed on: a sound file, a Sounds folder, FFmpeg, or a filediver.exe other than the one whose
SHA-256 THIRD_PARTY_NOTICES.md records (D-002).

The zip is Builds\Stratagym-<version>-win64.zip and holds one folder, Stratagym. The name of
the folder has no version in it on purpose: a player who extracts a new version over the old
one keeps the Sounds folder with the imported sounds, which is next to the exe.

Needs git, the GitHub CLI (gh, logged in) and the Unity version of the project, which is looked
for where Unity Hub installs editors.
#>
[CmdletBinding()]
param(
    # Stop after the zip: nothing is sent to GitHub.
    [switch]$SkipUpload,
    # Create the release as a draft, to be read and published on GitHub.
    [switch]$Draft,
    # Text for the top of the release, above the fixed part.
    [string]$Notes,
    # Path to Unity.exe, if it is not where Unity Hub puts it.
    [string]$Unity
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$App = 'Stratagym'
$Repo = Split-Path -Parent $PSScriptRoot
$Work = Join-Path ([IO.Path]::GetTempPath()) 'stratagym-release'

function Write-Step([string]$text) {
    Write-Host "== $text" -ForegroundColor Cyan
}

# Stops the script when the program that ran last failed.
function Assert-Ok([string]$what) {
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# The first group of a pattern in a file of the last commit.
function Read-Head([string]$path, [string]$pattern) {
    $text = git show "HEAD:$path"
    Assert-Ok "git show HEAD:$path"
    $found = $text | Select-String -Pattern $pattern | Select-Object -First 1
    if (-not $found) { throw "$path of the last commit has no line like $pattern" }
    $found.Matches[0].Groups[1].Value
}

function Find-Unity([string]$editor) {
    $folders = @(Join-Path $env:ProgramFiles 'Unity\Hub\Editor')
    $second = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
    if (Test-Path $second) {
        $folder = Get-Content $second -Raw | ConvertFrom-Json
        if ($folder) { $folders += $folder }
    }
    foreach ($folder in $folders) {
        $exe = Join-Path $folder "$editor\Editor\Unity.exe"
        if (Test-Path $exe) { return $exe }
    }
    throw "Unity $editor was not found in: $($folders -join ', '). Pass -Unity <path to Unity.exe>."
}

$programs = @('git', 'robocopy')
if (-not $SkipUpload) { $programs += 'gh' }
foreach ($program in $programs) {
    if (-not (Get-Command $program -ErrorAction SilentlyContinue)) { throw "$program is not installed or not on PATH." }
}

Push-Location $Repo
try {
    $sha = (git rev-parse HEAD).Trim()
    Assert-Ok 'git rev-parse HEAD'
    $short = $sha.Substring(0, 7)
    $version = Read-Head 'ProjectSettings/ProjectSettings.asset' '^\s*bundleVersion:\s*(\S+)\s*$'
    $editor = Read-Head 'ProjectSettings/ProjectVersion.txt' '^m_EditorVersion:\s*(\S+)\s*$'
    $tag = "v$version"
    $zipName = "$App-$version-win64.zip"
    $zip = Join-Path $Repo "Builds\$zipName"

    if (-not $Unity) { $Unity = Find-Unity $editor }
    elseif (-not (Test-Path $Unity)) { throw "There is no $Unity." }

    $dirty = @(git status --porcelain)
    Assert-Ok 'git status'

    Write-Host "$App $version, commit $short, Unity $editor"

    if ($SkipUpload) {
        if ($dirty) {
            Write-Warning "$($dirty.Count) changed or new files are not committed and are not in this build: it is made from the commit $short."
        }
    }
    else {
        gh auth status *> $null
        if ($LASTEXITCODE -ne 0) { throw 'gh is not logged in: run "gh auth login".' }
        if ($dirty) {
            throw "$($dirty.Count) changed or new files are not committed. A release is built from the last commit: commit them or put them away first."
        }
        gh api "repos/{owner}/{repo}/commits/$sha" --silent 2> $null
        if ($LASTEXITCODE -ne 0) { throw "The commit $short is not on GitHub: push it first." }
        gh release view $tag --json tagName *> $null
        if ($LASTEXITCODE -eq 0) {
            throw "The release $tag exists already. Raise the version in Project Settings > Player, commit and push."
        }
        $tagged = gh api "repos/{owner}/{repo}/git/ref/tags/$tag" --jq '.object.sha' 2> $null
        if ($LASTEXITCODE -eq 0 -and $tagged -ne $sha) {
            throw "The tag $tag exists on GitHub and is not the commit $short."
        }
    }

    Write-Step "Exporting the commit $short"
    if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }
    $src = Join-Path $Work 'src'
    $stage = Join-Path $Work $App
    New-Item -ItemType Directory -Force $src, $stage | Out-Null
    $export = Join-Path $Work 'src.zip'
    git archive --format=zip -0 -o $export HEAD Assets Packages ProjectSettings LICENSE THIRD_PARTY_NOTICES.md README.md
    Assert-Ok 'git archive'
    [IO.Compression.ZipFile]::ExtractToDirectory($export, $src)
    Remove-Item $export

    $library = Join-Path $Repo 'Library'
    if (Test-Path $library) {
        Write-Step 'Copying the import cache (Library)'
        # Bee holds absolute paths of the original project and fails the build of a copy;
        # ilpp.pid makes a batch build stop the helper process of an Editor that is open.
        robocopy $library (Join-Path $src 'Library') /E /MT:16 /R:0 /W:0 /XD (Join-Path $library 'Bee') /XF ilpp.pid /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) {
            Write-Warning 'Some files of Library could not be copied (is the Editor busy?). Unity imports again what is missing.'
        }
    }

    Write-Step "Building with Unity $editor (a few minutes)"
    $log = Join-Path $Work 'build.log'
    $exe = Join-Path $stage "$App.exe"
    $unityArguments = "-batchmode -quit -projectPath `"$src`" -buildWindows64Player `"$exe`" -logFile `"$log`""
    # Not Start-Process -Wait: that waits for every process Unity starts, and one of them (an
    # adb server, where the Android module is installed) stays alive after the build.
    $unityProcess = Start-Process -FilePath $Unity -ArgumentList $unityArguments -PassThru
    $null = $unityProcess.Handle
    if (-not $unityProcess.WaitForExit(30 * 60 * 1000)) {
        $unityProcess.Kill()
        throw "Unity did not finish in 30 minutes. Its log is $log"
    }
    $succeeded = (Test-Path $log) -and (Select-String -Path $log -SimpleMatch 'Build Finished, Result: Success' -Quiet)
    if ($unityProcess.ExitCode -ne 0 -or -not $succeeded) {
        throw "The build failed (exit code $($unityProcess.ExitCode)). Its log is $log"
    }

    Write-Step 'Removing what does not ship'
    Get-ChildItem $stage -Directory |
        Where-Object { $_.Name -match '_DoNotShip$|_ButDontShipItWithYourGame$' } |
        ForEach-Object {
            Write-Host "   $($_.Name)"
            Remove-Item $_.FullName -Recurse -Force
        }
    foreach ($doc in 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'README.md') {
        Copy-Item (Join-Path $src $doc) $stage
    }

    Write-Step 'Checking what is in it'
    $filediver = "${App}_Data\StreamingAssets\filediver"
    foreach ($needed in "$App.exe", 'UnityPlayer.dll', "${App}_Data", "$filediver\filediver.exe", "$filediver\LICENSE.txt") {
        if (-not (Test-Path (Join-Path $stage $needed))) { throw "The build has no $needed." }
    }
    $banned = @(Get-ChildItem $stage -Recurse -Force | Where-Object {
            $_.Name -eq 'Sounds' -or $_.Name -like 'ffmpeg*' -or $_.Extension -in '.wav', '.wem', '.bnk', '.haptic'
        })
    if ($banned) {
        throw "These must not be in a release (DECISIONS.md D-001, D-002):`n$($banned.FullName -join "`n")"
    }
    $hash = (Get-FileHash (Join-Path $stage "$filediver\filediver.exe") -Algorithm SHA256).Hash
    if (-not (Select-String -Path (Join-Path $stage 'THIRD_PARTY_NOTICES.md') -SimpleMatch $hash -Quiet)) {
        throw "THIRD_PARTY_NOTICES.md does not record the SHA-256 of the filediver.exe in the build ($hash)."
    }

    Write-Step "Packing $zipName"
    New-Item -ItemType Directory -Force (Split-Path -Parent $zip) | Out-Null
    if (Test-Path $zip) { Remove-Item $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $files = @(Get-ChildItem $stage -Recurse -File).Count
    $megabytes = [math]::Round((Get-Item $zip).Length / 1MB)
    Write-Host "   $files files, $megabytes MB: $zip"

    # The copy of the project is 2 GB with its Library and has done its work. The build itself
    # and Unity's log stay in the temporary folder until the next run.
    Remove-Item $src -Recurse -Force -ErrorAction SilentlyContinue

    if ($SkipUpload) {
        Write-Host 'Not sent to GitHub (-SkipUpload).'
        return
    }

    # ponytail: the build is not started before it goes out; the script only knows that Unity
    # called it a success. Worth a run of -selftest here once a release has shipped broken.
    Write-Step "Publishing $tag on GitHub"
    $text = @"
## Install

Download ``$zipName``, extract it and run ``$App.exe`` in the ``$App`` folder. Windows only. To update, extract the new zip over the old folder: your loadouts and the imported game sounds stay.

The app is not signed, so Windows may say "Windows protected your PC" at the first start: choose **More info**, then **Run anyway**.

$App is an unofficial fan project. It is not affiliated with or endorsed by Arrowhead Game Studios or Sony Interactive Entertainment. No file from the game is in the download.
"@
    if ($Notes) { $text = "$Notes`n`n$text" }
    $notesFile = Join-Path $Work 'notes.md'
    Set-Content -Path $notesFile -Value $text -Encoding utf8
    $ghArguments = @('release', 'create', $tag, $zip, '--target', $sha, '--title', "$App $version",
        '--notes-file', $notesFile, '--generate-notes')
    if ($Draft) { $ghArguments += '--draft' }
    gh @ghArguments
    Assert-Ok 'gh release create'
    if ($Draft) { Write-Host "$tag is a draft: read it at the address above and publish it there." }
}
finally {
    Pop-Location
}
