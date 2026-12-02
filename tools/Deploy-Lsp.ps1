# Deploys the Lily# language server to the INSTALLED VS Code extension.
#
# `dotnet publish -o editors/vscode/server` alone only updates the repo copy;
# the editor launches its own copy under
# %USERPROFILE%\.vscode\extensions\yotsuda.lilysharp-<ver>\server.
#
# WHAT MAKES A DEPLOY CERTAIN IS THE CHECK AT THE END, NOT THE COPY.
# This script used to finish by printing the deployed ProductVersion and telling you
# to reload the window. That reports the copy it ATTEMPTED, not the copy that landed:
# a locked file, a half-written tree, or a deploy into a folder the editor no longer
# loads all end with the same green line. Every deploy now ends with a byte
# comparison of every file it placed, an assertion that the server the editor will
# launch is the one this run published, AND A LAUNCH OF IT. Bytes on disk are not a
# working server: this machine's Smart App Control refuses to load locally built
# unsigned assemblies, and a deploy that lands perfectly then leaves a dead preview
# is the same mystery in a new place (user report 2026-08-25). Any of the three
# failing throws.
#
# Usage: pwsh tools/Deploy-Lsp.ps1 [-Configuration Release] [-SkipCompile]
# Afterwards: run "Developer: Reload Window" in VS Code.
#
# Claude Code sessions do not have to be closed: when lilysharp is registered with Claude Code, its
# MCP server is registered to a copy of each deploy (%LOCALAPPDATA%\LilySharp\mcp-dev), and new
# sessions get the new build (see "the MCP server's copy" below).

param(
    [string]$Configuration = 'Release',
    [switch]$SkipCompile
)

$ErrorActionPreference = 'Stop'

# ONE DEPLOY AT A TIME, ON THIS MACHINE. A publish begins by deleting editors\vscode\server, so a
# second deploy started during the first emptied the tree the first was comparing, and that one
# failed its check with "N file(s) do not match", every one of them EXTRA (seen twice 2026-11-03: the
# owner's build beside a session's deploy). Worse, the two could race for the same installed folder.
# The later one waits. The lock is the OS's on an open file, so a deploy that is killed lets go of it
# by dying; the file left behind means nothing. It is one lock for every clone: they share the extension.
function Enter-DeployLock {
    $path = Join-Path ([IO.Path]::GetTempPath()) 'lilysharp-deploy.lock'
    $deadline = (Get-Date).AddMinutes(15)
    $said = $false
    while ($true) {
        try {
            $held = [IO.FileStream]::new($path, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::Read)
            $held.SetLength(0)
            $line = [Text.Encoding]::UTF8.GetBytes("pid $PID since $(Get-Date -Format HH:mm:ss)")
            $held.Write($line, 0, $line.Length)
            $held.Flush()
            return $held
        }
        catch [IO.IOException] {
            $who = try { $r = [IO.StreamReader]::new([IO.FileStream]::new($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)); try { $r.ReadToEnd() } finally { $r.Dispose() } } catch { 'unknown' }
            if ((Get-Date) -gt $deadline) { throw "Another deploy has held the lock for 15 minutes ($who). If nothing is deploying, it will let go when that process ends." }
            if (-not $said) { Write-Host "Another deploy is running ($who) - waiting for it to finish..." -ForegroundColor Yellow; $said = $true }
            Start-Sleep -Milliseconds 500
        }
    }
}
$deployLock = Enter-DeployLock
try {

$repoRoot = Split-Path $PSScriptRoot -Parent
$repoServer = Join-Path $repoRoot 'editors\vscode\server'
$repoExt = Join-Path $repoRoot 'editors\vscode'

# A shell started before Node.js (or the .NET SDK) was installed keeps the PATH it
# was born with, so `npm` is "not found" although the installer already put it on
# the machine PATH (seen 2026-09-16: C:\Program Files\nodejs on the machine PATH,
# absent from the session's). Re-read PATH from the registry before calling a tool missing.
if (-not (Get-Command npm -ErrorAction SilentlyContinue) -or -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    $env:Path = (@(
        [Environment]::GetEnvironmentVariable('Path', 'Machine') -split ';'
        [Environment]::GetEnvironmentVariable('Path', 'User') -split ';'
        $env:Path -split ';'
    ) | Where-Object { $_ } | Select-Object -Unique) -join ';'
}

# Runs a native command whose stderr is redirected. Windows PowerShell 5.1 turns every
# redirected stderr line into an ErrorRecord, and under $ErrorActionPreference = 'Stop'
# the first one -- a harmless warning -- ends the script. The exit code is the verdict.
function Invoke-Native([scriptblock]$Command) {
    $ErrorActionPreference = 'Continue'
    & $Command
}

# The server is published for the runtime that will launch it, not for x64 by
# assumption: on an ARM64 PC a win-x64 publish carries only the x64 libSkiaSharp.dll,
# which the native arm64 `dotnet` cannot load. `dotnet --info` names its own RID.
function Get-DotnetRid {
    $info = Invoke-Native { dotnet --info 2>&1 }
    $m = [regex]::Match(($info | Out-String), '(?m)^\s*RID:\s*(win-\S+)')
    if ($m.Success) { return $m.Groups[1].Value }
    switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        'Arm64' { return 'win-arm64' }
        'X86' { return 'win-x86' }
        default { return 'win-x64' }
    }
}

# ---------------------------------------------------------------- helpers ----

# Every file under $Root, keyed by its path relative to $Root, with its hash.
# The comparison below is by CONTENT and not by timestamp: a copy that fails
# halfway leaves files whose timestamps are new and whose bytes are the old ones.
function Get-TreeHashes([string]$Root) {
    $map = @{}
    if (-not (Test-Path $Root)) { return $map }
    $prefix = (Resolve-Path $Root).Path.TrimEnd('\') + '\'
    foreach ($f in Get-ChildItem $Root -Recurse -File -Force) {
        $map[$f.FullName.Substring($prefix.Length)] = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
    }
    return $map
}

# Names every way the two trees disagree. An EXTRA file on the destination is a real
# difference: a stale assembly the new publish no longer emits is still loadable, and
# a self-contained leftover is exactly what makes the client launch the apphost
# directly instead of running it through `dotnet`.
function Compare-Tree([hashtable]$Source, [hashtable]$Dest, [string]$Label) {
    $problems = @()
    foreach ($k in $Source.Keys) {
        if (-not $Dest.ContainsKey($k)) { $problems += "$Label/$k MISSING" }
        elseif ($Dest[$k] -ne $Source[$k]) { $problems += "$Label/$k DIFFERS" }
    }
    foreach ($k in $Dest.Keys) {
        if (-not $Source.ContainsKey($k)) { $problems += "$Label/$k EXTRA" }
    }
    return $problems
}

# The server processes THIS extension folder launched. Asked two ways on purpose:
# Win32_Process.CommandLine is null for a process this session cannot read, so the
# CommandLine filter alone can leave a live lock behind and the loop then spins its
# ten rounds against a process it never saw.
function Get-ServerProcesses([string]$ExtPath) {
    $found = @()
    $found += Get-Process -Name 'lilysharp-lsp' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($ExtPath, [StringComparison]::OrdinalIgnoreCase) }
    $leaf = Split-Path $ExtPath -Leaf
    $found += Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' OR Name='lilysharp-lsp.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -like "*$leaf*" } |
        ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }
    return @($found | Where-Object { $_ } | Sort-Object Id -Unique)
}

function Stop-ServerProcesses([string]$ExtPath) {
    $killed = @()
    foreach ($p in Get-ServerProcesses $ExtPath) {
        $killed += "$($p.ProcessName)($($p.Id))"
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
    }
    return $killed
}

# Launches the deployed server and reports why it would not run, or $null when it
# does. Closing stdin makes an LSP see EOF and exit 0 immediately, so this costs
# milliseconds; a server the OS refuses dies with a FileLoadException instead.
# MEASURED both ways on 2026-08-25: an allowed build exits 0 after printing
# "LSP Server starting...", a blocked one exits -532462766 with 0x800711C7.
function Test-ServerLaunch([string]$Dll) {
    $psi = [Diagnostics.ProcessStartInfo]::new('dotnet', "`"$Dll`"")
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $p = [Diagnostics.Process]::Start($psi)
    $p.StandardInput.Close()
    $exited = $p.WaitForExit(15000)
    $err = $p.StandardError.ReadToEnd()
    if (-not $exited) { $p.Kill(); return $null }   # still listening: it loaded
    if ($p.ExitCode -eq 0) { return $null }
    return ($err -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
}

# ------------------------------------------------------- extension client ----

if (-not $SkipCompile) {
    # The compiler is a devDependency (esbuild), and editors/vscode/.gitignore keeps
    # node_modules/ out of the repo, so a checkout that has never run `npm ci` there
    # has no compiler at all. Without the bootstrap below `npm run compile` dies with
    # MODULE_NOT_FOUND: esbuild and the throw reported it as a COMPILE failure --
    # which sends the next reader looking for a type error in src/ that does not exist.
    Push-Location $repoExt
    try {
        if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
            throw 'npm was not found on PATH. Install Node.js (18+), or pass -SkipCompile to deploy the server alone.'
        }
        # A node_modules that EXISTS is not one that is complete: a dependency added to
        # package.json after this machine last installed (spessasynth_core, pngjs, jpeg-js
        # -- seen 2026-11-02) is absent, and esbuild then dies on a missing file under
        # node_modules, again reported as a compile failure. `npm ls` is npm's own
        # verdict on whether what is installed satisfies package.json (missing, invalid
        # or extraneous all exit non-zero), so it is asked rather than a folder test.
        $needInstall = -not (Test-Path (Join-Path $repoExt 'node_modules'))
        if (-not $needInstall) {
            Invoke-Native { npm ls --depth=0 --silent 2>&1 } | Out-Null
            $needInstall = $LASTEXITCODE -ne 0
        }
        if ($needInstall) {
            Write-Host 'node_modules missing or out of date - installing extension dependencies...'
            if (Test-Path (Join-Path $repoExt 'package-lock.json')) { npm ci } else { npm install }
            if ($LASTEXITCODE -ne 0) { throw "npm install failed ($LASTEXITCODE)" }
        }
        Write-Host 'Compiling extension TypeScript...'
        npm run compile
        $compileExit = $LASTEXITCODE
    }
    finally { Pop-Location }
    if ($compileExit -ne 0) { throw "esbuild compile failed ($compileExit)" }
}

# --------------------------------------------------------------- publish -----

# Clean first: a prior SELF-CONTAINED publish leaves coreclr + the bundled runtime,
# which the client would detect and then launch the (framework-dependent) apphost
# DIRECTLY and fail. A clean framework-dependent publish keeps dev deploys fast and
# the client correctly runs it via `dotnet`. (Marketplace builds are self-contained
# via editors/vscode/publish-marketplace.ps1.)
function Publish-Server([string[]]$Extra) {
    if (Test-Path $repoServer) { Remove-Item $repoServer -Recurse -Force }
    # Out-Host, NOT the pipeline: a PowerShell function returns EVERY object written
    # to its output stream, so letting the publish log through makes the caller's
    # $builtVersion an array of build lines with the version at the end -- which the
    # identity check below then reports as a copy that did not land.
    # ReadyToRun: the server is precompiled, so the first renders after a launch do
    # not wait for the JIT. Every Reload Window relaunches the server cold, and the
    # editor's first previews were paying for it -- MEASURED (session 329, the
    # 3-page bench.lys, a bar inserted mid-score over real stdio): first svg after
    # didOpen 2.1-5.0 s with JIT against 1.3-1.5 s ReadyToRun, the first insertion
    # 0.7-1.0 s against 0.43-0.45 s, and the next ones 0.21-0.32 s against
    # 0.15-0.19 s. ReadyToRun needs a RID; --self-contained false keeps the
    # framework-dependent shape the client runs via `dotnet` (no coreclr beside it).
    dotnet publish (Join-Path $repoRoot 'LilySharp.Lsp') -c $Configuration -o $repoServer --nologo `
        -r $rid --self-contained false -p:PublishReadyToRun=true @Extra | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
    # lysc beside the server, as the Marketplace build carries it (publish-marketplace.ps1,
    # release.yml): the OMR reader engraves with it to check a scan against the text, and the
    # extension hands it the one in server\. Without it every check said "no lysc found" (owner's
    # log 2026-10-29, Fix OMR Marks with AI: "verify did not run (exit 2)"). ReadyToRun here too,
    # or the second publish overwrites the server's precompiled Core.dll with a JIT-only one.
    dotnet publish (Join-Path $repoRoot 'LilySharp.Cli') -c $Configuration -o $repoServer --nologo `
        -r $rid --self-contained false -p:PublishReadyToRun=true @Extra | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (lysc) failed ($LASTEXITCODE)" }
    $dll = Join-Path $repoServer 'lilysharp-lsp.dll'
    if (-not (Test-Path $dll)) { throw "publish produced no lilysharp-lsp.dll in $repoServer" }
    if (-not (Test-Path (Join-Path $repoServer 'lysc.dll'))) { throw "publish produced no lysc.dll in $repoServer" }
    return [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
}

# ------------------------------------------------------ the MCP server's copy --

# CLAUDE CODE RUNS `lysc mcp` FROM A COPY, NOT FROM THE EXTENSION. A session's lysc holds its files
# (lysc.exe, and LilySharp.Core.dll and the rest it shares with the language server), and a folder
# with a file open cannot be renamed, so the swap below failed while any Claude Code session ran
# (owner's report 2026-12-02; measured the same day: Rename-Item of a server folder whose lysc mcp
# runs is "Access denied"). Killing those would cut every session's tools. So when lilysharp is
# registered with Claude Code, each deploy copies the server it published to
# %LOCALAPPDATA%\LilySharp\mcp-dev\<time> and registers that copy: a running session keeps the copy
# it started with, a new one gets this build. A copy no session runs is removed. This is for this
# machine's deploys alone: the extension a user installs registers its own lysc, as before.
$mcpCopies = Join-Path $env:LOCALAPPDATA 'LilySharp\mcp-dev'

# The lysc Claude Code is registered to run, or $null: no Claude Code, or lilysharp not registered.
function Get-ClaudeLysc {
    if (-not (Get-Command claude -ErrorAction SilentlyContinue)) { return $null }
    $said = Invoke-Native { claude mcp get lilysharp 2>&1 }
    if ($LASTEXITCODE -ne 0) { return $null }
    $m = [regex]::Match(($said | Out-String), '(?m)^\s*Command:\s*(.+?)\s*$')
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

function Publish-McpCopy {
    if ($null -eq (Get-ClaudeLysc)) { return }
    $copy = Join-Path $mcpCopies ('{0:yyyyMMdd-HHmmss-fff}' -f (Get-Date))
    New-Item -ItemType Directory -Path $mcpCopies -Force | Out-Null
    Copy-Item $repoServer $copy -Recurse -Force
    $lysc = Join-Path $copy 'lysc.exe'
    # A copy that cannot start (Smart App Control refusing it, as Test-ServerLaunch says of the
    # server) is not registered: closing stdin ends `lysc mcp` at once, exit 0.
    $psi = [Diagnostics.ProcessStartInfo]::new($lysc, 'mcp')
    $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.UseShellExecute = $false
    $p = [Diagnostics.Process]::Start($psi)
    $p.StandardInput.Close()
    if (-not $p.WaitForExit(15000)) { $p.Kill() }
    elseif ($p.ExitCode -ne 0) {
        Remove-Item $copy -Recurse -Force -ErrorAction SilentlyContinue
        Write-Warning "The MCP server's copy does not start (exit $($p.ExitCode)), so Claude Code's registration is left as it was: $($p.StandardError.ReadToEnd().Trim())"
        return
    }
    # The registration is not the deploy's verdict: what fails here is said, and the deploy goes on.
    Invoke-Native { claude mcp remove --scope user lilysharp 2>&1 } | Out-Null
    $said = Invoke-Native { claude mcp add --scope user lilysharp -- $lysc mcp 2>&1 }
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "claude mcp add failed, so Claude Code has no lilysharp server now - register it by hand: claude mcp add --scope user lilysharp -- `"$lysc`" mcp`n$($said | Out-String)"
        return
    }
    Write-Host "  Claude Code's MCP server registered to $lysc (new sessions)"
    # Older copies a session runs cannot be renamed, so they stay whole; the rest go.
    foreach ($old in Get-ChildItem $mcpCopies -Directory | Where-Object { $_.FullName -ne $copy }) {
        $removing = "$($old.FullName).removing"
        if ($old.Name -notlike '*.removing') {
            try { Rename-Item $old.FullName (Split-Path $removing -Leaf) -ErrorAction Stop } catch { continue }
        } else { $removing = $old.FullName }
        Remove-Item $removing -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$rid = Get-DotnetRid
Write-Host "Publishing LilySharp.Lsp ($Configuration, $rid)..."
$builtVersion = Publish-Server @()
Publish-McpCopy

# ---------------------------------------------------------- pick the target --

# ASK VS CODE WHICH EXTENSION IT LOADS rather than guessing from folder names.
# extensions.json is the editor's own registry, so it names the folder that will
# actually be launched -- including the case this machine is in, where an older
# publisher spelling (ytsuda.lilysharp-0.3.0) still has a folder on disk that the
# editor no longer loads. A deploy into that folder succeeds, verifies, and changes
# nothing the user can see, which is the worst kind of green.
function Find-InstalledExtension {
    $roots = @(
        $env:VSCODE_EXTENSIONS
        (Join-Path $env:USERPROFILE '.vscode\extensions')
        (Join-Path $env:USERPROFILE '.vscode-insiders\extensions')
    ) | Where-Object { $_ -and (Test-Path $_) }
    foreach ($root in $roots) {
        $manifest = Join-Path $root 'extensions.json'
        if (-not (Test-Path $manifest)) { continue }
        # Assigned first and piped second: in Windows PowerShell 5.1 ConvertFrom-Json
        # emits a JSON array as ONE object, and @(...) around it would filter the whole
        # registry as a single entry.
        $entries = Get-Content $manifest -Raw | ConvertFrom-Json
        $entry = $entries |
            Where-Object { $_.identifier.id -like '*.lilysharp' } |
            Sort-Object { $_.version } -Descending | Select-Object -First 1
        if (-not $entry) { continue }
        # location.path is a URI-ish '/c:/Users/...' form; make it a Windows path.
        $p = ($entry.location.path -replace '^/', '') -replace '/', '\'
        if (Test-Path $p) { return Get-Item $p }
    }
    # Fallback: the registry was unreadable, so scan. BOTH publisher spellings,
    # because the folder name is not the identifier.
    $guess = $roots |
        ForEach-Object { Get-ChildItem $_ -Directory -Filter '*.lilysharp-*' -ErrorAction SilentlyContinue } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($guess) { Write-Host "  extensions.json unreadable - guessed $($guess.Name) by folder date" -ForegroundColor Yellow }
    return $guess
}

$extDir = Find-InstalledExtension
if (-not $extDir) {
    # NOT INSTALLED YET (a fresh machine, or a VS Code reinstall that emptied the
    # extensions folder): install it once from a VSIX so there is a folder the editor
    # loads, then fall through to the normal swap + verification below. The VSIX
    # bundles the server/ that was just published, minus its .pdb files, which the
    # swap below restores so the byte comparison still covers the full tree.
    Write-Host 'No installed lilysharp extension found - installing it from a VSIX first...' -ForegroundColor Yellow
    & (Join-Path $PSScriptRoot 'Package-And-Install.ps1')
    $extDir = Find-InstalledExtension
    if (-not $extDir) {
        throw 'Package-And-Install.ps1 finished but VS Code still lists no lilysharp extension.'
    }
}
$dest = Join-Path $extDir.FullName 'server'
Write-Host "Deploying to $dest"

$wasRunning = Get-ServerProcesses $extDir.FullName
if ($wasRunning) {
    Write-Host "  a server is running from this extension: $(($wasRunning | ForEach-Object { "$($_.ProcessName)($($_.Id))" }) -join ', ')"
}

# An AI app's lysc running from the extension itself (a session started before its registration
# moved to a copy, or an app registered by hand) holds the folder, and is not killed: it is a
# session's tools. Said before anything is moved.
$mcpHere = @(Get-Process -Name 'lysc' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($extDir.FullName, [StringComparison]::OrdinalIgnoreCase) })
if ($mcpHere) {
    throw @"
lysc is running from the extension's server folder ($(($mcpHere | ForEach-Object { "pid $($_.Id)" }) -join ', ')), so it cannot be swapped.
These are AI app sessions (Claude Code) started before their MCP server was registered to a copy$(if (Get-ClaudeLysc) { " (now: $(Get-ClaudeLysc))" }).
Restart those sessions once (/exit, then claude again) and re-run; later deploys do not need it.
"@
}

# -------------------------------------------------------------- the copy -----

# Leftovers from an earlier run whose swapped-out directory was still locked.
Get-ChildItem $extDir.FullName -Directory -Filter 'server.old-*' -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }

# STAGE, THEN SWAP DIRECTORIES. The old shape cleaned $dest and copied into it, so a
# copy that lost the race left the INSTALLED EXTENSION EMPTY and threw -- worse than
# not deploying, and a state the next reader has to recognise before re-running.
# Staging copies into a directory nothing has open, and the only racy steps left are
# two renames.
# NOTE ON THE OLD REMARK, which said "a rename-swap does NOT work: assemblies are
# loaded without share-delete". That is true OF THE FILES and it is why this renames
# the DIRECTORY: NTFS lets a directory be renamed while files inside it are open,
# because the lock is on the file. What can still hold it is a handle on the
# DIRECTORY itself -- a process whose working directory is inside it -- which is why
# the kill-and-retry loop is kept underneath rather than replaced.
function Move-ServerIntoPlace {
    $staging = Join-Path $extDir.FullName 'server.deploy-tmp'
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    Copy-Item $repoServer $staging -Recurse -Force

    $ok = $false
    $rounds = 0
    $retiredPath = $null
    for ($round = 1; $round -le 10 -and -not $ok; $round++) {
        $rounds = $round
        # KILL FIRST, THEN HAMMER THE SWAP FOR A SHORT WINDOW. The handle drops the
        # instant the process dies and the language client needs a few milliseconds to
        # relaunch, so the rename has to be RETRIED CONTINUOUSLY rather than attempted
        # once per kill. Trying once per round is what made a deploy cost five crash
        # notifications: every attempt landed after the client had already restarted
        # the server, and the copy only went through when the client gave up (~5).
        $killed = Stop-ServerProcesses $extDir.FullName
        $deadline = (Get-Date).AddMilliseconds(800)
        do {
            try {
                # The first rename is the one that can be blocked; once $dest is out of
                # the way the second is a rename of a directory nothing has open, so the
                # retired path is remembered and not re-attempted.
                if (-not $retiredPath -and (Test-Path $dest)) {
                    $retired = 'server.old-{0:yyyyMMddHHmmssfff}' -f (Get-Date)
                    Rename-Item $dest $retired -ErrorAction Stop
                    $retiredPath = Join-Path $extDir.FullName $retired
                }
                Rename-Item $staging 'server' -ErrorAction Stop
                $ok = $true
            }
            catch { Start-Sleep -Milliseconds 25 }
        } while (-not $ok -and (Get-Date) -lt $deadline)
        if (-not $ok) {
            Write-Host "  round ${round}: still locked$(if ($killed) { " (killed $($killed -join ', '))" }), retrying..."
        }
    }
    if (-not $ok) {
        # Put the extension back the way it was before giving up.
        if ($retiredPath -and (Test-Path $retiredPath) -and -not (Test-Path $dest)) {
            Rename-Item $retiredPath 'server' -ErrorAction SilentlyContinue
        }
        Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
        throw "Could not swap $dest into place after $rounds rounds - close VS Code and re-run."
    }
    if ($retiredPath) { Remove-Item $retiredPath -Recurse -Force -ErrorAction SilentlyContinue }
    return $rounds
}

# EVERY FILE, BY CONTENT, against the tree the editor will launch -- not against the
# one the publish wrote. This is the step that turns "deployed" from a claim into a
# reading, and it is why this script exists in this shape.
function Assert-ServerTree {
    $problems = @(Compare-Tree (Get-TreeHashes $repoServer) (Get-TreeHashes $dest) 'server')
    if ($problems) {
        $problems | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        if ($problems.Count -gt 20) { Write-Host "  ... and $($problems.Count - 20) more" -ForegroundColor Red }
        throw "Deploy verification failed: $($problems.Count) file(s) do not match."
    }
    # ...and the build identity, which is the check that catches a deploy that copied
    # an OLD publish perfectly.
    $deployed = [System.Diagnostics.FileVersionInfo]::GetVersionInfo(
        (Join-Path $dest 'lilysharp-lsp.dll')).ProductVersion
    if ($deployed -ne $builtVersion) {
        throw "Deployed $deployed but published $builtVersion - the copy did not land."
    }
    return $deployed
}

# TWO ATTEMPTS, AND THE SECOND ONE EXISTS FOR A MEASURED REASON. Smart App Control
# refuses to load locally built unsigned assemblies it has decided against, and the
# .NET build is DETERMINISTIC -- the same source produces the same bytes, so the same
# file is refused every time and re-running the deploy can never help. Publishing with
# Deterministic=false gives the assembly a fresh MVID and therefore a file the policy
# has no verdict on. MEASURED 2026-08-25: the refused build and a Deterministic=false
# build of the same source hash differently (55A62816.. against 297A56D9..) and the
# second one launches. It is a retry and not a cure: the durable answer is the machine
# owner's decision about Smart App Control, which the throw below names.
$rounds = Move-ServerIntoPlace
Write-Host 'Verifying...'
$deployedVersion = Assert-ServerTree
$launchError = Test-ServerLaunch (Join-Path $dest 'lilysharp-lsp.dll')

if ($launchError) {
    Write-Host "  the deployed server does not start:" -ForegroundColor Yellow
    Write-Host "    $launchError" -ForegroundColor Yellow
    if ($launchError -match '0x800711C7|control policy|Code Integrity|WLDP') {
        Write-Host '  re-publishing with a fresh assembly identity (Deterministic=false)...' -ForegroundColor Yellow
        $builtVersion = Publish-Server @('-p:Deterministic=false')
        Publish-McpCopy
        $rounds = Move-ServerIntoPlace
        $deployedVersion = Assert-ServerTree
        $launchError = Test-ServerLaunch (Join-Path $dest 'lilysharp-lsp.dll')
    }
}
if ($launchError) {
    throw @"
The server was deployed and verified but the OS will not load it:
  $launchError
This machine has Smart App Control ON (HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy
VerifiedAndReputablePolicyState = 1), which blocks locally built unsigned assemblies.
The blocks are logged in Microsoft-Windows-CodeIntegrity/Operational (event 3077).
Turning Smart App Control off is the only durable fix and it CANNOT BE UNDONE without
reinstalling Windows, so it is the machine owner's call - see
memory/smart-app-control-blocks-lilysharp-dlls.md.
"@
}

# Grammar + client assets are not locked by the server process - plain copy.
# media/ carries the WEBVIEW's own copy of Emmentaler. A stale copy draws the right
# layout with the wrong glyphs: after the 2.26.0 font swap the installed preview kept
# the 2.24.4 woff2 and rendered noteheads as triangles, because 73 of the 115 PUA
# assignments moved between the two fonts (LilyPond looks glyphs up by feta NAME).
# The manifest too, so contributed settings / labels / commands deploy; VS Code
# re-reads package.json on the next window reload.
# walkthrough/ carries the pages of the manifest's walkthrough steps (and the first song). The
# manifest alone deployed the steps without their pages: every step selected raised "Error
# reading markdown document at file:///…/walkthrough/cantoria.md" (owner's report 2026-11-18).
$assets = @('syntaxes', 'out', 'media', 'walkthrough')
foreach ($a in $assets) {
    $src = Join-Path $repoExt $a
    if (-not (Test-Path $src)) { continue }
    $dst = Join-Path $extDir.FullName $a
    if (-not (Test-Path $dst)) { New-Item -ItemType Directory -Path $dst | Out-Null }
    Copy-Item "$src\*" $dst -Recurse -Force
}
Copy-Item (Join-Path $repoExt 'package.json') $extDir.FullName -Force

$problems = @()
foreach ($a in $assets) {
    $src = Join-Path $repoExt $a
    if (-not (Test-Path $src)) { continue }
    # This direction only: the destination may legitimately hold an asset the packaged
    # VSIX carried and the repo no longer ships. Everything the repo HAS must be there
    # and identical.
    $problems += @(Compare-Tree (Get-TreeHashes $src) (Get-TreeHashes (Join-Path $extDir.FullName $a)) $a |
        Where-Object { $_ -notlike '*EXTRA' })
}
if ((Get-FileHash (Join-Path $repoExt 'package.json') -Algorithm SHA256).Hash -ne
    (Get-FileHash (Join-Path $extDir.FullName 'package.json') -Algorithm SHA256).Hash) {
    $problems += 'package.json DIFFERS'
}
if ($problems) {
    $problems | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    throw "Deploy verification failed: $($problems.Count) asset file(s) do not match."
}

# Informational only, so a machine without git (a source ZIP) skips it rather than
# failing a deploy that already landed and verified.
$head = $null
if (Get-Command git -ErrorAction SilentlyContinue) {
    $head = Invoke-Native { git -C $repoRoot rev-parse HEAD 2>$null }
    if ($LASTEXITCODE -ne 0) { $head = $null }
}
if ($head) {
    $stamped = ($deployedVersion -split '\+')[-1]
    if ($stamped -and $head -notlike "$stamped*" -and $stamped -notlike "$head*") {
        Write-Host "  version stamp $stamped is not this HEAD ($($head.Substring(0, 8)))" -ForegroundColor Yellow
    }
    $dirty = @(Invoke-Native { git -C $repoRoot status --porcelain 2>$null })
    if ($dirty) {
        Write-Host "  NOTE: the working tree has $($dirty.Count) uncommitted change(s), so the" -ForegroundColor Yellow
        Write-Host '        stamped commit names the build BASE, not its contents.' -ForegroundColor Yellow
    }
}


# --------------------------------------------------------------- finish ------

# A RUNNING SERVER STILL HAS THE OLD ASSEMBLY MAPPED. The files on disk are new, every
# check above passes, and the editor keeps answering from the image it loaded when it
# started -- which is the failure this script exists to prevent and the one easiest to
# mistake for "the fix did not work" (user report 2026-08-25: three layout fixes were
# reported as still broken because the preview held the previous image). Kill it so
# the client relaunches from what was just deployed.
$still = Stop-ServerProcesses $extDir.FullName
if ($still) { Write-Host "  stopped the old server ($($still -join ', ')) so the client reloads it" }

$fileCount = (Get-TreeHashes $dest).Count
Write-Host "Deployed $deployedVersion to $($extDir.Name)" -ForegroundColor Green
Write-Host "  $fileCount server files verified byte for byte (swap round $rounds)" -ForegroundColor Green
Write-Host 'Now run "Developer: Reload Window" in VS Code.'
# MEASURED 2026-09-09 (session 359): when package.json CHANGED (a new command, menu or
# setting), the first reload only DETECTS it -- the renderer logs "Invalidating Cache"
# with the old and the new manifest side by side, keeps running on the cached old one,
# and offers "Extensions have been modified on disk. Please reload the window." The
# contribution appears on the SECOND reload. A server-only deploy needs one.
Write-Host '  If the manifest (package.json) changed, reload TWICE: the first reload only notices the change.'

}
finally {
    # Not left to the process: this script is often run in a console that stays open.
    $deployLock.Dispose()
}
