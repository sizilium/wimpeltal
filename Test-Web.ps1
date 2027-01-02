<#
Runs the browser tests in Wimpeltal.Test\Web against one package with a fixed
matrix and writes a run receipt (receipt.json) to -Out.

  .\Test-Web.ps1 -Package publish\web                 # set "gate" (what Publish-Web.ps1 runs)
  .\Test-Web.ps1 -Package C:\stage\web -Set full -Out C:\temp\run1
  .\Test-Web.ps1 -Package publish\web -Only mobile_smoke -Browser firefox
  .\Test-Web.ps1 -Package C:\stage\web -Set full -Only mobile_smoke -Browser chrome -Profile end-watch   # one row

Sets: gate = fast release gate; full = everything that runs on a package
without private data; source = checks that read Wimpeltal.Web\wwwroot directly.
Exit code 0 only if every selected entry passed. In the gate a skipped entry
counts as a failure (a release must not pass because a browser was missing).
The package is served read-only on a free 127.0.0.1 port; nothing else is contacted.
#>
#Requires -Version 7
param(
    [string]$Package,
    [ValidateSet('gate', 'full', 'source')][string]$Set = 'gate',
    [string]$Out,
    [string[]]$Only,
    [string[]]$Browser,
    # Profile labels of the rows to run (wildcards allowed), e.g. end-m5-*; with -Only and
    # -Browser this selects exactly one row of the matrix.
    [string[]]$Profile,
    [string]$Dotnet = "dotnet",
    [int]$TimeoutMinutes = 15,
    # Rows that run at the same time. Each row has its own browser, log and screenshot
    # folder, and the package server answers in threads. 1 = one after the other.
    # 0 = three slots per four logical processors within the memory budget (up to 12).
    [ValidateRange(0, 12)][int]$Jobs = 0,
    # Receiver for crash_reports (set "source"): Hosting\crash-report.php needs php.exe;
    # the Python port of the server is a .py file. Without it that row is skipped.
    [string]$Receiver,
    # Gate: also run the tests whose source files did not change since they last passed.
    [switch]$Complete,
    [string[]]$History = @((Join-Path $PSScriptRoot 'publish')),
    [Parameter(DontShow)][string]$ReceiptDirectory,
    [Parameter(DontShow)][string]$ExpectedPackageHash,
    [switch]$List
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
. (Join-Path $root 'test-areas.ps1')
$passedBefore = if ($Set -eq 'gate' -and !$Complete -and !$Only) { Get-PassedTests -ReceiptRoot $History } else { @{} }
if (!$Jobs) {
    $freeGb = try { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB } catch { 3 }
    $cpuSlots = [math]::Floor([Environment]::ProcessorCount * 3 / 4)
    $ramSlots = [math]::Floor(($freeGb - 2) / 2)
    $Jobs = [int][math]::Max(1, [math]::Min(12, [math]::Min($cpuSlots, $ramSlots)))
}
$tests = Join-Path $root 'Wimpeltal.Test\Web'
if (!(Test-Path -LiteralPath $Dotnet)) { $Dotnet = 'dotnet' }
if (!$Package) {
    if ($Set -ne 'source') { throw 'Bitte -Package <Ordner> angeben (nur -Set source kommt ohne Paket aus).' }
    $Package = Join-Path $root 'Wimpeltal.Web\wwwroot'
}
$Package = (Resolve-Path -LiteralPath $Package).Path
if (!(Test-Path -LiteralPath (Join-Path $Package 'index.html'))) { throw "Kein Webpaket: $Package" }
if (!$Out) { $Out = Join-Path ([IO.Path]::GetTempPath()) "wimpeltal-web-run-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'))-$PID" }
$null = New-Item -ItemType Directory -Path $Out -Force
$Out = (Resolve-Path -LiteralPath $Out).Path

# One row per run: test script, browser, profile label, arguments, environment, sets.
# {url} = served package, {dir} = package folder, {out} = screenshot folder,
# {fixture:<name>} = a save exported by the C# suite (see $fixtures below).
function Row($script, $browser, $profile, $arguments, $sets, $environment = @{}) {
    [pscustomobject]@{ Script = $script; Browser = $browser; Profile = $profile; Args = $arguments
                       Sets = $sets; Env = $environment }
}
$matrix = @(
    Row guard_selftest chrome harness 'chrome' 'gate','full'
    Row guard_selftest 'firefox+webkit' harness 'firefox webkit' 'full'
    Row browser_smoke chrome desktop-de '{url} {out} chrome' 'gate','full' @{ WIMPELTAL_TEST_LANGUAGE = 'de' }
    Row browser_smoke firefox desktop-en '{url} {out} firefox' 'gate','full' @{ WIMPELTAL_TEST_LANGUAGE = 'en' }
    Row mobile_smoke chrome phone-de '{url} {out} chrome' 'gate','full'
    Row touch_hints chrome touch '{url} {out} chrome' 'gate','full'
    Row cursor_drag chrome touch+mouse '{url} {out} chrome' 'gate','full'
    Row play_comfort chrome tablet '{url} {out} chrome' 'gate','full'
    Row hud_figures chrome tablet '{url} {out} chrome' 'gate','full'
    Row island_world chrome 'phone+desktop' '{dir} {out} chrome' 'gate','full'
    Row island_world firefox 'phone+desktop' '{dir} {out} firefox' 'full'
    Row ship_load chrome phone '{dir} {fixture:format13} {out} chrome' 'gate','full'
    Row ship_move chrome 'phone+desktop' '{dir} {fixture:format13} {out} chrome' 'gate','full'
    Row ship_orders chrome phone '{dir} {fixture:seafaring} {out} chrome' 'gate','full'
    Row cursor_drag 'firefox+webkit' touch+mouse '{url} {out} firefox webkit' 'full'
    Row touch_hints firefox touch '{url} {out} firefox' 'full'
    Row keyboard_viewport webkit iphone-installed '{dir} {out} webkit' 'gate','full'
    Row keyboard_viewport firefox phone '{dir} {out} firefox' 'full'
    Row early_multiplayer chrome tablet '{dir} {out} chrome' 'gate','full'
    Row early_multiplayer webkit tablet '{dir} {out} webkit' 'full'
    # A real 110 minute co-op match: full replay, then the start from its world snapshot.
    Row coop_load chrome desktop '{dir} {out} chrome' 'gate','full'
    Row coop_wait chrome desktop '{dir} {out} chrome' 'gate','full'
    # Whole shared matches with two to four pages, saving and resuming.
    foreach ($match in 'multi_coop', 'multi_four') {
        foreach ($humans in 4, 3, 2) {
            Row $match chrome "phones-$humans" '{dir} {out} chrome' 'gate','full' @{ WIMPELTAL_TEST_HUMANS = "$humans" }
        }
    }
    Row lobby_layout chrome phone-tablet '{dir} {out} chrome' 'gate','full'
    Row lobby_layout firefox phone-tablet '{dir} {out} firefox' 'full'
    # Terrain faces at doubled atlas density (2.3.79 drew them as rectangles; no test looked at the ground).
    foreach ($p in 'desktop', 'phone', 'tablet-weak') {
        Row ground_masks chrome $p '{url} {fixture:format1} {out} chrome' 'gate','full' @{ WIMPELTAL_GROUND_PROFILE = $p }
    }
    Row ground_masks firefox 'desktop+phone' '{url} {fixture:format1} {out} firefox' 'full'
    Row ground_masks webkit 'desktop+phone' '{url} {fixture:format1} {out} webkit' 'full'
    Row mobile_smoke firefox phone-de '{url} {out} firefox' 'full'
    Row mobile_smoke chrome phone-weak-de '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_WEAK = '1' }
    Row mobile_smoke firefox phone-weak-de '{url} {out} firefox' 'gate','full' @{ WIMPELTAL_TEST_WEAK = '1' }
    # Long translations: French has the longest menu texts of the six languages.
    Row mobile_smoke chrome phone-fr '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr' }
    # Weak Android phone: the lite runtime starts (one dotnet.native from lite\) and reaches a game.
    Row mobile_smoke chrome phone-weak-android '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_WEAK = '1'; WIMPELTAL_TEST_ANDROID = '1' }
    Row mobile_smoke firefox phone-weak-fr '{url} {out} firefox' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr'; WIMPELTAL_TEST_WEAK = '1' }
    # Patrol, food rations and both production chains on a phone, from a fixture.
    Row phone_actions chrome phone-de '{url} {out} chrome {fixture:fortress}' 'full'
    Row phone_actions firefox phone-fr '{url} {out} firefox {fixture:fortress}' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr' }
    Row startup_stages chrome phone '{url}' 'gate','full'
    Row intro_video chrome 'phone+desktop' '{url} {out} chrome' 'gate','full'
    Row intro_video firefox 'phone+desktop' '{url} {out} firefox' 'full'
    Row advisor chrome 'phone+desktop' '{url} {fixture:advisor} {out} chrome' 'gate','full'
    Row advisor firefox 'phone+desktop' '{url} {fixture:advisor} {out} firefox' 'full'
    Row tutorial_ground chrome 'desktop' '{url} {out} chrome' 'gate','full'
    Row tutorial_jost chrome 'phone+tablet' '{url} {out} chrome' 'full'
    Row bow_reserve chrome 'phone+desktop' '{url} {out} chrome' 'full'
    Row bow_reserve firefox 'phone+desktop' '{url} {out} firefox' 'full'
    Row advisor_actions chrome 'phone+desktop' '{url} {fixture:advisor} {out} chrome' 'full'
    Row advisor_opening chrome 'phone+desktop' '{url} {fixture:advisor} {out} chrome' 'full'
    Row advisor_targets chrome 'phone+desktop' '{url} {fixture:advisor} {out} chrome' 'gate','full'
    Row advisor_targets firefox 'phone+desktop' '{url} {fixture:advisor} {out} firefox' 'full'
    Row startup_smoke chrome desktop '{url} chrome' 'gate','full'
    # Same start without ?diagnose=1: the default path visitors get.
    Row startup_smoke chrome desktop-plain '{url} chrome' 'gate','full' @{ WIMPELTAL_TEST_PLAIN = '1' }
    Row startup_smoke firefox desktop '{url} firefox' 'full'
    Row startup_smoke webkit desktop '{url} webkit' 'full'
    Row tablet_start chrome ipad '{url} chrome' 'full'
    Row tablet_start firefox ipad '{url} firefox' 'full'
    Row tablet_start webkit ipad '{url} webkit' 'gate','full'
    Row tablet_start chrome android-2048 '{url} chrome' 'gate','full' @{ WIMPELTAL_TEST_ANDROID = '1'; WIMPELTAL_TEST_2048 = '1' }
    # The iPad runtime must not fall back to interpreting hot code (Record-Tablet.ps1).
    Row tablet_speed chrome ipad-late-game '{dir} chrome' 'gate','full'
    Row tablet_start firefox android-2048 '{url} firefox' 'full' @{ WIMPELTAL_TEST_ANDROID = '1'; WIMPELTAL_TEST_2048 = '1' }
    # Offline play in a real browser (the only rows with service workers allowed, about 3 min).
    Row offline_start chrome desktop '{dir} chrome' 'gate','full'
    Row offline_start firefox desktop '{dir} firefox' 'full'
    Row offline_start webkit desktop '{dir} webkit' 'full'
    Row legacy_saves chrome desktop '{url} chrome' 'gate','full'
    Row legacy_saves firefox desktop '{url} firefox' 'gate','full'
    Row chronicle_save chrome desktop '{url} {out} chrome' 'gate','full'
    Row chronicle_save firefox desktop '{url} {out} firefox' 'full'
    Row chronicle_replay chrome 'phone+desktop' '{url} {out} chrome' 'full'
    Row chronicle_replay firefox 'phone+desktop' '{url} {out} firefox' 'full'
    Row startup_language chrome phone '{url} chrome' 'full'
    Row startup_language firefox phone '{url} firefox' 'full'
    Row startup_language webkit phone '{url} webkit' 'full'
    Row save_conflicts chrome phone '{dir} chrome' 'full'
    Row save_conflicts firefox phone '{dir} firefox' 'full'
    Row save_conflicts webkit phone '{dir} webkit' 'full'
    Row road_junction chrome desktop '{url} {out} chrome' 'full'
    Row road_junction firefox phone '{url} {out} firefox' 'full'
    Row road_junction webkit phone '{url} {out} webkit' 'full'
    Row sheet_crops chrome desktop '{dir} chrome' 'full'
    Row css_bundle chrome 'desktop+phone' '{dir} {out} chrome' 'full'
    Row sheet_crops webkit desktop '{dir} webkit' 'full'
    Row building_shadows chrome desktop '{url} {out} chrome' 'full'
    Row building_shadows firefox desktop '{url} {out} firefox' 'full'
    Row building_shadows webkit desktop '{url} {out} webkit' 'full'
    Row boot_recovery chrome tablets '{url}' 'full'
    # One row per fault, so that a failing mode does not hide the others.
    foreach ($mode in 'once', 'repeat', 'missing', 'alloc') {
        Row graphics_recovery chrome "ipad-$mode" "{url} $mode chrome" 'full'
    }
    Row performance chrome desktop-high '{dir} {fixture:format1} --budget' 'full'
    Row performance chrome phone-weak '{dir} {fixture:format1} --weak --budget' 'full'
    Row performance firefox desktop-high '{dir} {fixture:format1} --firefox --budget' 'full'
    Row performance firefox phone-weak '{dir} {fixture:format1} --firefox --weak --budget' 'full'
    # Every language once in Chrome (de and fr are above).
    foreach ($lang in 'en', 'it', 'es', 'nl') {
        Row browser_smoke chrome "desktop-$lang" '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = $lang }
        Row mobile_smoke chrome "phone-$lang" '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = $lang }
    }
    Row browser_smoke chrome desktop-fr '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr' }
    Row mobile_smoke chrome phone-sync '{dir} {out} chrome' 'full' @{ WIMPELTAL_SYNC_TEST = '1' }
    Row mobile_smoke firefox phone-sync '{dir} {out} firefox' 'full' @{ WIMPELTAL_SYNC_TEST = '1' }
    Row mobile_smoke chrome phone-tavern '{url} {out} chrome' 'full' @{ WIMPELTAL_TAVERN_TEST = '1' }
    Row mobile_smoke firefox phone-tavern '{url} {out} firefox' 'full' @{ WIMPELTAL_TAVERN_TEST = '1' }
    Row mobile_smoke chrome phone-help '{url} {out} chrome' 'full' @{ WIMPELTAL_PHONE_HELP = '1' }
    Row mobile_smoke firefox phone-help '{url} {out} firefox' 'full' @{ WIMPELTAL_PHONE_HELP = '1' }
    # End of a game from saves the C# suite exports ({fixture:end}).
    foreach ($b in 'chrome', 'firefox') {
        Row mobile_smoke $b end-victory "{url} {out} $b" 'full' @{ WIMPELTAL_END_SAVE = '{fixture:end}\Victory.save' }
        Row mobile_smoke $b end-defeat "{url} {out} $b" 'full' @{ WIMPELTAL_END_SAVE = '{fixture:end}\Defeat.save' }
        Row mobile_smoke $b end-watch "{url} {out} $b" 'full' @{ WIMPELTAL_END_SAVE = '{fixture:end}\Watch.save' }
        Row mobile_smoke $b end-m5-victory "{url} {out} $b" 'full' @{ WIMPELTAL_END_SAVE = '{fixture:end}\m5\Victory.save'; WIMPELTAL_END_MISSION = '5' }
        Row mobile_smoke $b end-m5-defeat "{url} {out} $b" 'full' @{ WIMPELTAL_END_SAVE = '{fixture:end}\m5\Defeat.save'; WIMPELTAL_END_MISSION = '5' }
    }
    Row result_flow chrome 'all-views-de' '{url} {fixture:end} {out} chrome' 'full'
    Row result_flow chrome 'all-views-fr' '{url} {fixture:end} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr' }
    Row result_flow firefox 'all-views-de' '{url} {fixture:end} {out} firefox' 'full'
    Row tablet_start webkit ipad-cold3 '{url} webkit' 'full' @{ WIMPELTAL_COLD_STARTS = '3' }
    foreach ($b in 'chrome', 'firefox') {
        Row mission_select $b all-views-de "{url} {out} $b" 'full'
        Row save_list $b phone "{url} {out} $b" 'full'
        Row player_marks $b report "{url} {out} $b" 'full'
        Row touch_targets $b touch "{url} {out} $b" 'full'
        Row start_overflow $b phone-6-languages "{url} {out} $b" 'full'
    }
    Row mission_select chrome all-views-fr '{url} {out} chrome' 'full' @{ WIMPELTAL_TEST_LANGUAGE = 'fr' }
    foreach ($b in 'chrome', 'firefox', 'webkit') {
        Row hub_overflow $b phone-6-languages "{url} $b" 'full'
        Row art_addresses $b desktop "{dir} $b" 'full'
    }
    # WebKit: page.goto times out (30 s) on the second load with the stalled Blazor stub in
    # check_records, 3 of 3 runs (2.3.77a, Playwright WebKit 26 on Windows); not run there.
    # Steps 1 and 2 expect repair R1-Web item 3 (a package built after 2.3.77a).
    foreach ($b in 'chrome', 'firefox') { Row crash_safety $b desktop "{url} $b" 'full' }
    # Repairs of R1-Web (2.3.77). In the gate: report_order (3-5 s, all browsers) and
    # engine_fault in Chrome (about 90 s; it guards the last good checkpoint). Times of 2.3.77+.
    foreach ($b in 'chrome', 'firefox', 'webkit') {
        Row engine_fault $b desktop "{url} $b" $(if ($b -eq 'chrome') { @('gate', 'full') } else { 'full' })
        Row report_order $b desktop "{url} $b" 'gate', 'full'
        Row startup_watchdog $b desktop "{url} $b" 'full'
        Row run_records $b desktop "{url} $b" 'full'
    }
    foreach ($b in 'chrome', 'firefox') {
        Row double_choice $b result "{url} {fixture:end} $b" 'full'
        Row watch_modes $b phone "{url} {fixture:watch} $b" 'full'
        Row save_tombstone $b phone "{url} $b" 'full'
        Row letter_fit $b phone-6-languages "{url} $b" 'full'
    }
    # Guards of Publish-Web.ps1 on a fake publish root under %TEMP%. They need a plain
    # `dotnet publish` wwwroot of the current tree ({fixture:webpublish}), not the package.
    # Case 'previous' needs esbuild: on PATH or $env:WIMPELTAL_ESBUILD = <esbuild.exe> before the run.
    Row publish_guards pwsh guards '{fixture:webpublish}' 'full'
    foreach ($b in 'chrome', 'firefox', 'webkit') {
        Row crash_reports $b receiver "{receiver} $b" 'source'
    }
    Row language_keys node source '' 'source'
    # Sheet and cell numbers in the build script, the crop tool and the C# painter against sheet-grid.js.
    Row sheet_numbers node source '' 'source'
    Row home_icon node source '' 'source'
    # Offline play: worker and page module against a stand-in for cache and network.
    Row offline_logic node source '' 'source'
    Row input_rules node source '' 'source'
    Row minimap_home node source '' 'source'
    Row yard_rest node source '' 'source'
    Row minimap_refresh 'chrome+firefox+webkit' source '' 'source'
    Row render_budget node source '' 'source'
    Row campaign_storage 'chrome+firefox+webkit' source '' 'source'
    Row advisor_history 'chrome+firefox+webkit' source '' 'source'
    Row sync_profile 'chrome+firefox+webkit' source '' 'source'
    Row sync_merge 'chrome+firefox' source '' 'source'
    Row sync_resume 'chrome+firefox' source '' 'source'
    Row sync_lost_reply 'chrome+firefox' source '' 'source'
    Row field_frames 'chrome+firefox' source '{out}' 'source'
    Row entrance_shader 'chrome+firefox' source '' 'source'
    Row ambience_levels 'chrome+firefox' source '' 'source'
)
# 'a,b' from pwsh -File arrives as one string.
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Browser = @($Browser | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$supported = @('chrome', 'firefox', 'webkit')
if ($Set -eq 'source') { $supported += 'node' }
foreach ($b in $Browser) { if ($b -notin $supported) { throw "Unbekannter Browser '$b' ($($supported -join ', '))." } }
foreach ($o in $Only) { if ($o -notin $matrix.Script) { throw "Unbekannter Test '$o'." } }
$selected = @($matrix | Where-Object { $Set -in $_.Sets })
if ($Only) { $selected = @($selected | Where-Object { $_.Script -in $Only }) }
$Profile = @($Profile | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if ($Profile) { $selected = @($selected | Where-Object { $p = $_.Profile; $Profile | Where-Object { $p -like $_ } }) }
if ($Browser) { $selected = @($selected | Where-Object { ($_.Browser -split '\+' | Where-Object { $_ -in $Browser }) }) }
if ($List) { $selected | Format-Table Script, Browser, Profile, Args -AutoSize; return }
if (!$selected) { throw "Keine Testzeile ausgewählt." }

function Start-Logged([string]$file, [string[]]$arguments, [hashtable]$environment, [string]$log, [int]$minutes) {
    $psi = [Diagnostics.ProcessStartInfo]::new($file)
    foreach ($a in $arguments) { $psi.ArgumentList.Add($a) }
    $psi.WorkingDirectory = $root
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $null = $psi.Environment.Remove('PYTHONPATH')
    $psi.Environment['PYTHONIOENCODING'] = 'utf-8'
    foreach ($key in $environment.Keys) { $psi.Environment[$key] = [string]$environment[$key] }
    $process = [Diagnostics.Process]::Start($psi)
    return [pscustomobject]@{
        Process = $process; Log = $log; Deadline = [DateTime]::UtcNow.AddMinutes($minutes)
        Stdout = $process.StandardOutput.ReadToEndAsync(); Stderr = $process.StandardError.ReadToEndAsync()
    }
}
# The result of a started process, or nothing while it still runs within its time (-Wait blocks).
function Receive-Logged($handle, [switch]$Wait) {
    $process = $handle.Process
    $finished = $true
    if ($Wait) {
        $finished = $process.WaitForExit([int][math]::Max(0, ($handle.Deadline - [DateTime]::UtcNow).TotalMilliseconds))
    } elseif (!$process.HasExited) {
        if ([DateTime]::UtcNow -lt $handle.Deadline) { return $null }
        $finished = $false
    }
    if (!$finished) { $process.Kill($true) }
    $process.WaitForExit()
    $text = $handle.Stdout.Result + $handle.Stderr.Result
    [IO.File]::WriteAllText($handle.Log, $text, [Text.UTF8Encoding]::new($false))
    return [pscustomobject]@{ Code = if ($finished) { $process.ExitCode } else { 'timeout' }; Text = $text }
}
function Invoke-Logged([string]$file, [string[]]$arguments, [hashtable]$environment, [string]$log, [int]$minutes) {
    return Receive-Logged (Start-Logged $file $arguments $environment $log $minutes) -Wait
}

# Package identity for the receipt. The content hash is recomputed and compared
# with build.json so the receipt names exactly the files that were tested.
$py = 'py'
# Never pick up modules from a foreign PYTHONPATH (also for the direct calls below).
$env:PYTHONPATH = $null
$env:PYTHONDONTWRITEBYTECODE = '1'
$info = (& $py -X utf8 (Join-Path $tests 'harness.py') info $Package) | ConvertFrom-Json
$actualHash = (& $py -X utf8 (Join-Path $tests 'harness.py') hash $Package).Trim()
$packageEntry = [ordered]@{
    folder = Split-Path -Leaf $Package
    version = $info.version
    contentSha256 = $actualHash
    buildJson = [bool]$info.contentSha256
    buildJsonMatches = if ($info.contentSha256) { $info.contentSha256 -eq $actualHash } else { $null }
    runtimes = $info.runtimes
    lite = $info.lite
}
if ($ExpectedPackageHash -and ($actualHash -ne $ExpectedPackageHash -or !$packageEntry.buildJsonMatches)) {
    throw "Das Paket stimmt nicht mit dem aktuellen Build überein."
}
if ($info.contentSha256 -and $info.contentSha256 -ne $actualHash) {
    Write-Warning "Inhalt weicht von build.json ab: Paket wurde nach dem Build verändert."
}

# Fixtures the C# suite exports on request (never the owner's saves).
$fixtureDir = Join-Path $Out 'fixtures'
$fixtureArtifacts = Join-Path $Out 'fixture-build'
$fixtures = @{}
function Get-Fixture([string]$name) {
    if ($fixtures.ContainsKey($name)) { return $fixtures[$name] }
    $null = New-Item -ItemType Directory -Path $fixtureDir -Force
    switch ($name) {
        { $_ -in 'format1','format13' } {
            $file = $name -replace 'format','format-'
            $path = Join-Path $fixtureDir "$file.save"
            $source = Join-Path $root "Wimpeltal.Test\Fixtures\Saves\$file.save.gz"
            $in = [IO.File]::OpenRead($source)
            try {
                $zip = [IO.Compression.GZipStream]::new($in, [IO.Compression.CompressionMode]::Decompress)
                $outFile = [IO.File]::Create($path)
                try { $zip.CopyTo($outFile) } finally { $outFile.Dispose(); $zip.Dispose() }
            } finally { $in.Dispose() }
        }
        'advisor' {
            $path = Join-Path $fixtureDir 'advisor'
            $null = New-Item -ItemType Directory -Path $path -Force
            $artifacts = $fixtureArtifacts
            $environment = @{
                WIMPELTAL_THREE_HOUSES = Join-Path $path 'Haus.save'
                WIMPELTAL_ADVISOR_EXPAND = Join-Path $path 'Holz.save'
                WIMPELTAL_ADVISOR_FOOD = Join-Path $path 'Essen.save'
                WIMPELTAL_ADVISOR_SWAP = Join-Path $path 'Wache.save'
                WIMPELTAL_ADVISOR_CARRIER = Join-Path $path 'Traeger.save'
                WIMPELTAL_ADVISOR_WATCH = Join-Path $path 'Bewachung.save'
                WIMPELTAL_ADVISOR_BOAT = Join-Path $path 'Boot.save'
                WIMPELTAL_ADVISOR_SHORTCUT = Join-Path $path 'Weg.save'
            }
            $filter = @(
                'FullyQualifiedName~AdvisorWarnsBeforeOrderingRoadsToDuplicateSites'
                'FullyQualifiedName~AdvisorExpansionActuallyReachesTheMissingWood'
                'FullyQualifiedName~AdvisorSuggestsFoodProductionBeforeLookingForTheRoadAndHonoursAllocation'
                'FullyQualifiedName~AdvisorNeedsRealReliefInTheRightZone'
                'FullyQualifiedName~AdvisorFollowsAWorkingCarrierAfterLoading'
                'FullyQualifiedName~AdvisorExplainsGarrisonOnlyLateWithFoodTimberAndStone'
                'FullyQualifiedName~AdvisorFindsAShortcutForRealShipmentsAndTheNewCarrierUsesIt'
            ) -join '|'
            $result = Invoke-Logged $Dotnet @('test', (Join-Path $root 'Wimpeltal.Test\Wimpeltal.Test.csproj'), '-c', 'Release',
                '--artifacts-path', $artifacts, '--filter', $filter) $environment (Join-Path $fixtureDir 'advisor.log') 10
            if ($result.Code -ne 0 -or ($environment.Values | Where-Object { !(Test-Path -LiteralPath $_) })) {
                throw "Fixture 'advisor' konnte nicht erzeugt werden (siehe $fixtureDir\advisor.log)."
            }
        }
        'seafaring' {
            # Ships, a landing and a siege for ship_orders.py.
            $path = Join-Path $fixtureDir 'seafaring'
            $null = New-Item -ItemType Directory -Path $path -Force
            $artifacts = $fixtureArtifacts
            $result = Invoke-Logged $Dotnet @('test', (Join-Path $root 'Wimpeltal.Test\Wimpeltal.Test.csproj'), '-c', 'Release',
                '--artifacts-path', $artifacts, '--filter', 'FullyQualifiedName~SeaScenes') `
                @{ SEA_STATES = $path } (Join-Path $fixtureDir 'seafaring.log') 10
            if ($result.Code -ne 0 -or ('P1equip','P2taken','P3waits','S0harbour','S5hurt' | Where-Object { !(Test-Path -LiteralPath (Join-Path $path "$_.save")) })) {
                throw "Fixture 'seafaring' konnte nicht erzeugt werden (siehe $fixtureDir\seafaring.log)."
            }
        }
        'fortress' {
            $path = Join-Path $fixtureDir 'Fortress.save'
            $artifacts = $fixtureArtifacts
            $result = Invoke-Logged $Dotnet @('test', (Join-Path $root 'Wimpeltal.Test\Wimpeltal.Test.csproj'), '-c', 'Release',
                '--artifacts-path', $artifacts, '--filter', 'FullyQualifiedName~FortressShowsAtMostFourDistinctSentries') `
                @{ WIMPELTAL_FORTRESS_SAVE = $path } (Join-Path $fixtureDir 'fortress.log') 10
            if ($result.Code -ne 0 -or !(Test-Path -LiteralPath $path)) { throw "Fixture 'fortress' konnte nicht erzeugt werden (siehe $fixtureDir\fortress.log)." }
        }
        'end' {
            # Victory/Defeat (free game), Watch, Hint, and m5\ m31\ as missions 5 and 31 (result_flow.py).
            $path = Join-Path $fixtureDir 'end'
            $artifacts = $fixtureArtifacts
            $runs = @(
                @{ Dir = $path; Mission = $null; Filter = 'FullyQualifiedName~LastCastleFallsToAnInvadingKnight|FullyQualifiedName~TheHumanCastleFallsWhileTwoRivalsFightOn|FullyQualifiedName~HintSaveForTheBrowserHasOpenMistakes' }
                @{ Dir = (Join-Path $path 'm5'); Mission = '5'; Filter = 'FullyQualifiedName~LastCastleFallsToAnInvadingKnight' }
                @{ Dir = (Join-Path $path 'm31'); Mission = '31'; Filter = 'FullyQualifiedName~LastCastleFallsToAnInvadingKnight' }
            )
            foreach ($run in $runs) {
                $null = New-Item -ItemType Directory -Path $run.Dir -Force
                $environment = @{ WIMPELTAL_END_DIR = $run.Dir }
                if ($run.Mission) { $environment.WIMPELTAL_END_MISSION = $run.Mission }
                $result = Invoke-Logged $Dotnet @('test', (Join-Path $root 'Wimpeltal.Test\Wimpeltal.Test.csproj'), '-c', 'Release',
                    '--artifacts-path', $artifacts, '--filter', $run.Filter) $environment (Join-Path $fixtureDir 'end.log') 10
                if ($result.Code -ne 0 -or !(Test-Path -LiteralPath (Join-Path $run.Dir 'Victory.save'))) { throw "Fixture 'end' konnte nicht erzeugt werden (siehe $fixtureDir\end.log)." }
            }
        }
        'webpublish' {
            # A plain (non-AOT) dotnet publish of Wimpeltal.Web from this tree, for publish_guards.py.
            $publishDir = Join-Path $fixtureDir 'webpublish'
            $artifacts = $fixtureArtifacts
            $result = Invoke-Logged $Dotnet @('publish', (Join-Path $root 'Wimpeltal.Web\Wimpeltal.Web.csproj'), '-c', 'Release',
                '-o', $publishDir, '--artifacts-path', $artifacts) @{} (Join-Path $fixtureDir 'webpublish.log') 20
            $path = Join-Path $publishDir 'wwwroot'
            if ($result.Code -ne 0 -or !(Test-Path -LiteralPath (Join-Path $path 'index.html'))) { throw "Fixture 'webpublish' konnte nicht erzeugt werden (siehe $fixtureDir\webpublish.log)." }
        }
        'watch' {
            # watch_modes.py: Fortress.save and Watch.save in one folder.
            $path = Join-Path $fixtureDir 'watch'
            $null = New-Item -ItemType Directory -Path $path -Force
            Copy-Item -LiteralPath (Get-Fixture 'fortress') -Destination (Join-Path $path 'Fortress.save') -Force
            Copy-Item -LiteralPath (Join-Path (Get-Fixture 'end') 'Watch.save') -Destination (Join-Path $path 'Watch.save') -Force
        }
        default { throw "Unbekannte Fixture $name" }
    }
    $fixtures[$name] = $path
    return $path
}

$server = $null
$url = $null
if ($selected | Where-Object { $_.Args -match '\{url\}' }) {
    $psi = [Diagnostics.ProcessStartInfo]::new($py)
    $psi.CreateNoWindow = $true
    foreach ($a in @('-X', 'utf8', (Join-Path $tests 'harness.py'), 'serve', $Package)) { $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $null = $psi.Environment.Remove('PYTHONPATH')
    $server = [Diagnostics.Process]::Start($psi)
    $line = $server.StandardOutput.ReadLine()
    if ($line -notmatch '^PORT (\d+)$') { $server.Kill($true); throw "Testserver startete nicht: $line" }
    $url = "http://127.0.0.1:$($Matches[1])/"
}

$results = [Collections.Generic.List[object]]::new()
$started = [DateTime]::UtcNow
$heavy = 'multi_four', 'multi_coop'
$running = [Collections.Generic.List[object]]::new()
$peakRows = 0
$peakSlots = 0
Write-Host "Webtests: $Jobs parallele Plätze, Koop und Klassisch getrennt, Zeitmessung separat."
try {
    # Prepare the rows one after the other (a fixture may run the C# suite), then run
    # -Jobs of them at a time. The receipt keeps the order of the matrix.
    $index = 0
    $unchanged = @{}
    $queue = [Collections.Generic.List[object]]::new()
    foreach ($row in $selected) {
        $index++
        $shots = Join-Path $Out ("shots\{0:d2}-{1}-{2}-{3}" -f $index, $row.Script, $row.Browser, $row.Profile)
        $log = Join-Path $Out ("{0:d2}-{1}-{2}-{3}.log" -f $index, $row.Script, ($row.Browser -replace '\+', '_'), $row.Profile)
        $arguments = @()
        $environment = @{}
        $prepared = $null
        $skip = $null
        $inputs = Get-TestInputs $row.Script $row.Browser
        $testedWith = if ($inputs) { $passedBefore["$($row.Script)|$($row.Browser)|$($row.Profile)|$inputs"] }
        if ($testedWith) {
            Write-Host "[$index/$($selected.Count)] $($row.Script) $($row.Browser) $($row.Profile) ... unverändert seit $testedWith"
            $unchanged[$index] = [ordered]@{ test = $row.Script; browser = $row.Browser; profile = $row.Profile
                result = 'unchanged'; seconds = 0; inputs = $inputs; testedWith = $testedWith }
            continue
        }
        try {
            foreach ($token in ($row.Args -split ' ' | Where-Object { $_ })) {
                $arguments += switch -Regex ($token) {
                    '^\{url\}$' { $url }
                    '^\{dir\}$' { $Package }
                    '^\{out\}$' { $null = New-Item -ItemType Directory -Path $shots -Force; $shots }
                    '^\{fixture:(\w+)\}$' { Get-Fixture $Matches[1] }
                    '^\{receiver\}$' {
                        if (!$Receiver) { $skip = 'kein -Receiver angegeben (php.exe oder wimpeltal_reports.py)'; break }
                        (Resolve-Path -LiteralPath $Receiver).Path
                    }
                    default { $token }
                }
            }
            # Environment values may name a fixture too: {fixture:end}\Victory.save.
            foreach ($key in $row.Env.Keys) {
                $environment[$key] = [regex]::Replace([string]$row.Env[$key], '\{fixture:(\w+)\}', { param($m) Get-Fixture $m.Groups[1].Value })
            }
        } catch {
            # A missing fixture fails this row only; the run goes on and the receipt is written.
            $prepared = "$_"
        }
        $script = Join-Path $tests "$($row.Script).py"
        $command = if (Test-Path -LiteralPath $script) { @($py, '-X', 'utf8', $script) } else { @('node', (Join-Path $tests "$($row.Script).mjs")) }
        $queue.Add([pscustomobject]@{
            Slots = if ($row.Script -eq 'tablet_speed') { $Jobs }
                    # Co-op checks shared 4x speed. The game correctly cancels it on
                    # slow frames, so give the extra AI simulation time to keep up.
                    # At 4x each human also has an AI. Avoid running two such matches
                    # together on an eight-slot machine while keeping light tests parallel.
                    elseif ($row.Script -eq 'multi_coop') {
                        $seats = [int]$row.Env.WIMPELTAL_TEST_HUMANS
                        [math]::Min(2 * $seats, $Jobs)
                    }
                    elseif ($row.Script -in $heavy) { [math]::Min([int]$row.Env.WIMPELTAL_TEST_HUMANS, $Jobs) }
                    elseif ($row.Script -in @('coop_load','coop_wait')) { [math]::Min(3,$Jobs) }
                    else { 1 }
            Index = $index; Row = $row; Log = $log; Arguments = $arguments; Environment = $environment
            Prepared = $prepared; Skip = $skip; Inputs = $inputs; Command = $command; Handle = $null; Run = $null; Watch = $null; First = $null
        })
    }
    # Longest first (times of the last receipts), so that no slow row runs alone at the end.
    if ($Jobs -gt 1) {
        $known = @{}
        $previousRuns = foreach ($folder in $History) {
            Get-ChildItem -LiteralPath $folder -Filter 'test-receipt-*.json' -File -ErrorAction SilentlyContinue
        }
        foreach ($old in $previousRuns | Sort-Object LastWriteTime | Select-Object -Last 20) {
            try { foreach ($r in (Get-Content -LiteralPath $old.FullName -Raw | ConvertFrom-Json).results) {
                if ($r.result -eq 'passed' -and $r.seconds -gt 0) {
                    $known["$($r.test)|$($r.browser)|$($r.profile)"] = $r.seconds
                }
            } } catch { }
        }
        $sorted = @($queue.ToArray() | Sort-Object -Stable -Descending {
            $key = "$($_.Row.Script)|$($_.Row.Browser)|$($_.Row.Profile)"
            if ($_.Row.Script -eq 'tablet_speed') { -1 }
            elseif ($_.Row.Script -in $heavy) { 1000000 + [double]$known[$key] }
            elseif ($known.ContainsKey($key)) { [double]$known[$key] } else { 120 }
        })
        $queue.Clear()
        $queue.AddRange([object[]]$sorted)
    }
    $finishedRows = @{}
    $repeats = 0
    $used = 0
    while ($queue.Count -or $running.Count) {
        while ($queue.Count -and $used -lt $Jobs) {
            # At most two full matches, always of the same kind. Mixing modes
            # used to lose start taps under load. Fill smaller gaps with other
            # tests, but reserve room for the next match once both finish.
            $activeMatches = @($running | Where-Object { $_.Row.Script -in $heavy })
            $at = 0
            while ($at -lt $queue.Count -and $activeMatches.Count) {
                $candidate = $queue[$at]
                if ($used + $candidate.Slots -le $Jobs -and
                    ($candidate.Row.Script -notin $heavy -or
                     ($activeMatches.Count -eq 1 -and $candidate.Row.Script -eq $activeMatches[0].Row.Script))) { break }
                $at++
            }
            if ($at -eq $queue.Count -or $used + $queue[$at].Slots -gt $Jobs) { break }
            $job = $queue[$at]
            $queue.RemoveAt($at)
            $used += $job.Slots
            $job.Watch = [Diagnostics.Stopwatch]::StartNew()
            if ($Jobs -eq 1) {
                Write-Host ("[{0}/{1}] {2} {3} {4} ..." -f $job.Index, $selected.Count, $job.Row.Script, $job.Row.Browser, $job.Row.Profile) -NoNewline
            }
            if ($job.Skip) {
                [IO.File]::WriteAllText($job.Log, "SKIPPED: $($job.Skip)`n")
                $job.Run = [pscustomobject]@{ Code = 77; Text = "SKIPPED: $($job.Skip)" }
            } elseif ($job.Prepared) {
                [IO.File]::WriteAllText($job.Log, "NOT RUN: $($job.Prepared)`n")
                $job.Run = [pscustomobject]@{ Code = 1; Text = "NOT RUN: $($job.Prepared)" }
            } else {
                $job.Handle = Start-Logged $job.Command[0] (@($job.Command | Select-Object -Skip 1) + $job.Arguments) $job.Environment $job.Log $TimeoutMinutes
            }
            $running.Add($job)
            $peakRows = [math]::Max($peakRows, $running.Count)
            $peakSlots = [math]::Max($peakSlots, $used)
        }
        foreach ($job in @($running)) {
            if (!$job.Run) { $job.Run = Receive-Logged $job.Handle }
            if (!$job.Run) { continue }
            $null = $running.Remove($job)
            $used -= $job.Slots
            $run = $job.Run
            $seconds = [math]::Round($job.Watch.Elapsed.TotalSeconds, 1)
            $state = switch ($run.Code) { 0 { 'passed' } 77 { 'skipped' } default { 'failed' } }
            $tail = (($run.Text -split "`r?`n" | Where-Object { $_.Trim() }) | Select-Object -Last 4) -join "`n"
            if ($Jobs -eq 1) { Write-Host " $state ($seconds s)" }
            else { Write-Host ("[{0}/{1}] {2} {3} {4} ... {5} ({6} s)" -f $job.Index, $selected.Count, $job.Row.Script, $job.Row.Browser, $job.Row.Profile, $state, $seconds) }
            if ($state -ne 'passed') { Write-Host $tail }
            # Many browsers at once can starve one of them. A red row of the gate gets one
            # more run with the machine to itself. Red twice is red. The receipt keeps both.
            if ($state -eq 'failed' -and $Set -eq 'gate' -and $Jobs -gt 1 -and !$job.First -and !$job.Prepared -and $repeats -lt 3) {
                $repeats++
                $job.First = [ordered]@{ seconds = $seconds; detail = $tail; log = Split-Path -Leaf $job.Log }
                $job.Log = $job.Log -replace '\.log$', '-allein.log'
                $job.Slots = $Jobs; $job.Handle = $null; $job.Run = $null
                $queue.Add($job)
                Write-Host '    wird am Ende allein wiederholt'
                continue
            }
            $finishedRows[$job.Index] = [ordered]@{
                test = $job.Row.Script; browser = $job.Row.Browser; profile = $job.Row.Profile
                environment = $job.Environment; result = $state; exitCode = $run.Code; seconds = $seconds
                command = (@($job.Command) + $job.Arguments | ForEach-Object { if ("$_" -match '\s') { '"' + $_ + '"' } else { "$_" } }) -join ' '
                log = Split-Path -Leaf $job.Log
                inputs = $job.Inputs
                detail = if ($state -ne 'passed') { $tail } else { $null }
            }
            if ($job.First) { $finishedRows[$job.Index].firstRun = $job.First }
            # A stopped run keeps its passed tests for the next one.
            if ($Set -eq 'gate' -and $ReceiptDirectory -and $ExpectedPackageHash -and !$Only) {
                $kept = [ordered]@{ package = $packageEntry; fromPublish = $true; verdict = 'partial'; results = @($finishedRows.Values) }
                [IO.File]::WriteAllText((Join-Path $ReceiptDirectory "test-receipt-$($info.version)-teil.json"), ($kept | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
            }
        }
        if ($running.Count) { Start-Sleep -Milliseconds 200 }
    }
    foreach ($number in $unchanged.Keys) { $finishedRows[$number] = $unchanged[$number] }
    foreach ($number in ($finishedRows.Keys | Sort-Object)) { $results.Add($finishedRows[$number]) }
} finally {
    foreach ($job in $running) {
        if ($job.Handle -and !$job.Handle.Process.HasExited) {
            $job.Handle.Process.Kill($true)
            $job.Handle.Process.WaitForExit()
        }
    }
    if ($server -and !$server.HasExited) { $server.Kill($true) }
}
$usedBrowsers = @($results | ForEach-Object { $_.browser -split '\+' } | Where-Object { $_ -in 'chrome', 'firefox', 'webkit' } | Sort-Object -Unique)
$tools = [ordered]@{}
if ($usedBrowsers.Count) {
    try { $tools = (& $py -X utf8 (Join-Path $tests 'harness.py') versions @usedBrowsers) | ConvertFrom-Json } catch { $tools = "unavailable: $_" }
}
$summary = [ordered]@{
    passed = @($results | Where-Object { $_.result -eq 'passed' }).Count
    failed = @($results | Where-Object { $_.result -eq 'failed' }).Count
    skipped = @($results | Where-Object { $_.result -eq 'skipped' }).Count
    unchanged = @($results | Where-Object { $_.result -eq 'unchanged' }).Count
}
$second = @($results | Where-Object { $_.result -eq 'passed' -and $_.firstRun })
if ($second) { $summary.repeated = $second.Count; Write-Host "Erst allein grün: $(($second | ForEach-Object { "$($_.test) $($_.browser) $($_.profile)" }) -join ', ')" }
$ok = $summary.failed -eq 0 -and ($Set -ne 'gate' -or $summary.skipped -eq 0)
$receipt = [ordered]@{
    runner = 'Test-Web.ps1'
    set = $Set
    startedUtc = $started.ToString('yyyy-MM-ddTHH:mm:ssZ')
    finishedUtc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    package = $packageEntry
    machine = [ordered]@{ os = [Environment]::OSVersion.VersionString; cpus = [Environment]::ProcessorCount }
    jobs = $Jobs
    peakRows = $peakRows
    peakSlots = $peakSlots
    tools = $tools
    summary = $summary
    verdict = if ($ok) { 'passed' } else { 'failed' }
    results = $results
}
[IO.File]::WriteAllText((Join-Path $Out 'receipt.json'), ($receipt | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
Write-Host ("{0}: {1} passed, {2} failed, {3} skipped, {5} unchanged. Beleg: {4}" -f $receipt.verdict, $summary.passed, $summary.failed, $summary.skipped, (Join-Path $Out 'receipt.json'), $summary.unchanged)
exit $(if ($ok) { 0 } else { 1 })
