#Requires -Version 7
# Run with pwsh -File Wimpeltal.Test/Web/test_areas.ps1. No build, no changes to source files.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
. (Join-Path $root 'test-areas.ps1')

function Read-Fingerprints {
    $result = @{ csharp = Get-CSharpInputs }
    foreach ($key in $testAreas.Keys) {
        $name, $browser = $key -split ' '
        $result[$key] = Get-TestInputs $name $browser
        if (!$result[$key]) { throw "Kein Fingerabdruck für $key" }
    }
    $result
}
function Test-InputChange([string]$file, [string[]]$run, [string[]]$keep) {
    # Inject the changed digest beneath the real area mapping. Discard both
    # derived caches so a stale hit cannot turn an assertion green.
    $path = (Resolve-Path (Join-Path $root $file)).Path
    $original = $fileHashes[$path]
    if (!$original) { throw "Unbeachtete Datei $file" }
    $fileHashes[$path] = 'changed'
    $areaCache.Clear()
    $webFiles.Clear()
    $after = Read-Fingerprints
    $fileHashes[$path] = $original
    $changed = @($before.Keys | Where-Object { $after[$_] -ne $before[$_] })
    foreach ($key in $run) { if ($key -notin $changed) { throw "$file muss $key auslösen" } }
    foreach ($key in $keep) { if ($key -in $changed) { throw "$file löst unnötig $key aus" } }
    "$file -> $($changed.Count) von $($before.Count)"
}
foreach ($test in 'browser_smoke', 'mobile_smoke', 'startup_smoke', 'unknown') {
    if (Get-TestInputs $test 'chrome') { throw "$test muss immer laufen" }
}
if ((Get-WebModuleArea 'new/module.js') -ne 'shared') { throw 'Unbekanntes Modul' }
$before = Read-Fingerprints
$matchesToRun = 'multi_four', 'multi_coop', 'coop_load', 'coop_wait'
Test-InputChange 'Wimpeltal.Web/wwwroot/release-notes.js' 'mobile_smoke firefox' ($matchesToRun + 'legacy_saves', 'csharp')
Test-InputChange 'Wimpeltal.Web/wwwroot/garrison.css' 'touch_hints','engine_fault' ($matchesToRun + 'legacy_saves')
Test-InputChange 'Wimpeltal.Web/wwwroot/multiplayer-ui.js' $matchesToRun 'legacy_saves','csharp'
Test-InputChange 'Wimpeltal.Web/wwwroot/index.html' ($matchesToRun + 'legacy_saves','report_order') 'csharp'
Test-InputChange 'Wimpeltal.Web/wwwroot/wimpeltal.js' ($matchesToRun + 'ground_masks','legacy_saves') 'csharp'
Test-InputChange 'Wimpeltal.Web/wwwroot/storage.js' ($matchesToRun + 'legacy_saves','chronicle_save') 'csharp'
Test-InputChange 'Wimpeltal.Web/BrowserSaves.cs' 'legacy_saves','chronicle_save' 'csharp'
Test-InputChange 'Wimpeltal.Core/Game.cs' ($matchesToRun + 'legacy_saves','csharp') 'guard_selftest'
Test-InputChange 'Wimpeltal.Test/Fixtures/Saves/format-1.save.gz' 'ground_masks','legacy_saves','csharp' $matchesToRun
Test-InputChange 'Wimpeltal.Test/Web/keyboard_viewport.py' ($matchesToRun + 'lobby_layout','touch_hints') 'legacy_saves'
Test-InputChange 'Wimpeltal.Test/Web/record_tablet.py' 'tablet_speed' $matchesToRun
Test-InputChange 'Wimpeltal.Test/Web/chronicle_replay.py' 'chronicle_save' $matchesToRun

Test-InputChange 'Wimpeltal.Web/wwwroot/splendour-shaders.js' 'ground_masks','tutorial_ground' $matchesToRun
Test-InputChange 'Hosting/sw-kill.js' 'offline_start' $matchesToRun
Test-InputChange 'Wimpeltal.Web/wwwroot/advisor.webp' 'tutorial_ground','advisor' $matchesToRun
