# Which source files a release test depends on. Test-Web.ps1 (gate) and
# Publish-Web.ps1 (C# suite) skip a test whose files did not change since it last
# passed: the receipt keeps a fingerprint per test. Test-Web.ps1 -Complete / Publish-Web.ps1 -AllTests run everything.
# Keep the lists of exceptions narrow. An unfamiliar JS/CSS module, an inline
# script in index.html or any change to wimpeltal.js affects every page test.
# Only known feature modules can be left out of unrelated scenarios.
$webModules = @{
    news        = '^release-notes\.js$'
    reports     = '^(chronicle|report|rivals|result|victory)\.(js|css)$'
    military    = '^(garrison|knights|bow-post)\.(css|js)$'
    panels      = '^(distribution|production-guide|workplace|trade|ships|ship-ui|sea-pages|sea-words)\.(css|js)$'
    options     = '^options\.(js|css)$'
    multiplayer = '^(multiplayer(-ui)?|friends(-ui)?|direct-chat)\.(js|css)$'
    advisor     = '^(advisor(-labels|-panel)?|advice-history)\.(js|css)$'
    tutorial    = '^tutorial\.(js|css)$'
    saves       = '^(saves|online-saves|save-sync|profile-sync|storage|recovery|sync-panel)\.(js|css)$'
    offline     = '^(sw|offline)\.js$'
    drawing     = '^(landscape|meadow|massif|siege-(art|machine|people)|birds|blaze|building-stages|landmarks|scaffolds|skiff|splendour(-shaders)?|sea(-shaders)?|sea-(records|cards|art)|ship(-(model|people|shaders|damage))?|shipyard|harbour|squirrel|village|painted-settler|work-[^/]*)\.js$'
}
$drawing = '^/Wimpeltal\.Core/Render/|^/Wimpeltal\.Web/(WebAssets[^/]*|Browser(SiegeArt|Village|Scenery|Shore|Sea|Birds|Snow|Squirrel|Naps))\.cs$'
$areaFiles = @{
    engine      = 'Wimpeltal.Core/**.cs', 'Wimpeltal.Core/*.csproj', 'Wimpeltal.Web/**.cs', 'Wimpeltal.Web/*.csproj', 'Directory.Build.props#build'
    # The test project references Core and Network, plus two linked audio
    # sources and a WAV. AdvisorPlaythroughTests also reads advisor.js.
    simulation  = 'Wimpeltal.Core/**', 'Wimpeltal.Network/**.cs', 'Wimpeltal.Network/*.csproj', 'Directory.Build.props#build',
                  'Wimpeltal.Web/WebSound.cs', 'Wimpeltal.Web/WebToolSounds.cs', 'Wimpeltal.Web/wwwroot/duel-craft.wav', 'Wimpeltal.Web/wwwroot/advisor.js'
    csharp      = 'Wimpeltal.Test/**.cs', 'Wimpeltal.Test/**.csproj', 'Wimpeltal.Test/Fixtures/**'
    camera      = @('Wimpeltal.Core/Render/RenderMap*.cs')
    drawing     = 'Wimpeltal.Core/Render/**.cs', 'Wimpeltal.Web/*.cs', 'Wimpeltal.Web/wwwroot/*.webp', 'Wimpeltal.Web/wwwroot/art/**', 'Wimpeltal.Web/prepare-*.mjs'
    ground      = 'Wimpeltal.Web/BrowserLayer*.cs', 'Wimpeltal.Web/BrowserView.cs', 'Wimpeltal.Web/BrowserTexture.cs',
                  'Wimpeltal.Web/WebAssets.World.cs', 'Wimpeltal.Web/WebAssets.cs', 'Wimpeltal.Core/Render/**.cs',
                  'Wimpeltal.Web/wwwroot/terrain-materials.webp', 'Wimpeltal.Web/wwwroot/meadow.js', 'Wimpeltal.Web/wwwroot/massif.js', 'Wimpeltal.Web/wwwroot/landscape.js',
                  'Wimpeltal.Web/prepare-crops.mjs', 'Wimpeltal.Web/wwwroot/splendour*.js'
    offline     = @('Hosting/sw-kill.js')
    format1     = @('Wimpeltal.Test/Fixtures/Saves/format-1.save.gz')
    legacy      = @('Wimpeltal.Test/Fixtures/Saves/format-*.save.gz')
    coopSave    = @('Wimpeltal.Test/Fixtures/Saves/coop-*.json')
    seafaring   = 'Wimpeltal.Test/Wimpeltal.Core/SeaScenes.cs', 'Wimpeltal.Test/Wimpeltal.Core/LandingTests.cs', 'Wimpeltal.Test/Wimpeltal.Core/Sea*Tests.cs'
    lateGame    = @('Wimpeltal.Test/Fixtures/late-game.save.gz')
    advisorData = 'Wimpeltal.Web/wwwroot/advisor-*.json', 'Wimpeltal.Web/wwwroot/audio/advisor/**.mp3', 'Wimpeltal.Web/wwwroot/advisor.webp',
                  'Wimpeltal.Test/Wimpeltal.Core/Advisor*Tests.cs', 'Wimpeltal.Test/Wimpeltal.Test.csproj'
    intro       = @('Wimpeltal.Web/wwwroot/intro/*.mp4')
    audio       = 'Wimpeltal.Web/wwwroot/audio/*.mp3', 'Wimpeltal.Web/wwwroot/*.mp3', 'Wimpeltal.Web/wwwroot/*.wav'
    service     = @('Hosting/*.py')
    start       = 'Publish-Web.ps1', 'web-inputs.py', 'web-cache.ps1', 'check-strings.py', 'Wimpeltal.Web/tablet-*.aotprofile', 'Wimpeltal.Web/wwwroot/workers-directions.webp', 'Wimpeltal.Web/prepare-captions.mjs'
    harness     = 'Wimpeltal.Test/Web/harness.py', 'serve_web.py', 'Test-Web.ps1'
    shared      = 'Wimpeltal.Core/**.resx', 'Publish-Web.ps1#package', 'Wimpeltal.Web/wwwroot/wimpeltal.webmanifest'
}
# Profile and browser are part of the receipt key. Do not share successful
# results between the different player counts of a multiplayer scenario.
$matchAreas = 'multiplayer', 'service', 'saves'
$testAreas = @{
    guard_selftest = @('harness')
    ground_masks = 'ground', 'format1', 'saves'
    tutorial_ground = 'ground', 'tutorial', 'advisor', 'advisorData', 'saves', 'start', 'panels'
    offline_start = 'offline', 'saves', 'panels', 'start'
    legacy_saves = 'legacy', 'saves', 'start'
    chronicle_save = 'reports', 'saves', 'panels'
    engine_fault = 'panels', 'saves', 'start', 'military', 'reports'
    coop_load = $matchAreas + 'coopSave'
    coop_wait = $matchAreas
    multi_coop = $matchAreas + 'camera'
    multi_four = $matchAreas + 'camera'
    early_multiplayer = $matchAreas + 'start'
    keyboard_viewport = $matchAreas
    lobby_layout = $matchAreas + 'options'
    advisor = 'advisor', 'advisorData', 'saves', 'panels', 'reports', 'tutorial', 'military', 'options'
    advisor_targets = 'advisor', 'advisorData', 'saves', 'panels', 'reports', 'tutorial', 'military', 'options'
    intro_video = 'intro', 'start', 'advisor', 'saves', 'service', 'options'
    touch_hints = 'panels', 'saves', 'reports', 'advisor', 'military'
    cursor_drag = 'panels', 'saves', 'drawing'
    play_comfort = 'panels', 'audio', 'saves'
    hud_figures = 'panels', 'drawing', 'saves'
    island_world = 'camera', 'drawing', 'panels', 'options', 'saves'
    ship_load = 'drawing', 'panels', 'saves'
    ship_move = 'drawing', 'panels', 'saves', 'camera'
    ship_orders = 'drawing', 'panels', 'saves', 'seafaring'
    startup_stages = 'start', 'saves', 'panels', 'tutorial'
    tablet_speed = 'start', 'drawing', 'saves', 'lateGame'
    tablet_start = 'start', 'panels', 'reports', 'saves', 'drawing', 'options'
    report_order = 'start', 'saves'
    'browser_smoke firefox' = @($webModules.Keys) + 'audio', 'service'
    'mobile_smoke firefox' = @($webModules.Keys) + 'audio', 'service', 'legacy'
    # Without an entry, so in every release: browser_smoke, mobile_smoke and startup_smoke in Chrome.
}
$areaCache = @{}
$webFiles = @{}
$fileHashes = @{}
function Get-TextHash([string]$text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
}
function Get-SourceHash([string]$path) {
    if (!$fileHashes.ContainsKey($path)) {
        $fileHashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash
    }
    return $fileHashes[$path]
}
function Get-WebModuleArea([string]$name) {
    foreach ($key in $webModules.Keys) {
        if ($name -match $webModules[$key]) { return $key }
    }
    return 'shared'
}
function Initialize-WebAreas {
    $root = Join-Path $PSScriptRoot 'Wimpeltal.Web/wwwroot'
    foreach ($file in Get-ChildItem -LiteralPath $root -File -Recurse -ErrorAction Stop) {
        if ($file.Extension -notin '.js', '.mjs', '.css', '.html', '.json' -or $file.Name -match '^advisor-[a-z]{2}\.json$') { continue }
        $name = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
        $area = Get-WebModuleArea $name
        $webFiles[$area] += @("$name $(Get-SourceHash $file.FullName)")
    }
}
function Get-AreaHash([string]$area) {
    if ($areaCache.ContainsKey($area)) { return $areaCache[$area] }
    if (!$areaFiles.ContainsKey($area) -and !$webModules.ContainsKey($area)) { throw "Unbekannter Testbereich: $area" }
    if (($area -eq 'shared' -or $webModules.ContainsKey($area)) -and !$webFiles.Count) { Initialize-WebAreas }
    $lines = foreach ($entry in $areaFiles[$area]) {
        $pattern, $part = $entry -split '#', 2
        $deep = $pattern.Contains('**')
        $folder = Join-Path $PSScriptRoot $(if ($deep) { $pattern.Substring(0, $pattern.IndexOf('**')) } else { Split-Path -Parent $pattern })
        $filter = if ($deep) { '*' + $pattern.Substring($pattern.IndexOf('**') + 2) } else { Split-Path -Leaf $pattern }
        $found = @(Get-ChildItem -LiteralPath $folder -Filter $filter -File -Recurse:$deep -ErrorAction Stop |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj|__pycache__)[\\/]' })
        if (!$found) { throw "Testbereich ${area}: keine Datei zu $entry" }
        foreach ($file in $found) {
            $name = $file.FullName.Substring($PSScriptRoot.Length).Replace('\', '/')
            if ($area -eq 'engine' -and $name -match $drawing) { continue }
            if ($area -eq 'drawing' -and $file.Extension -eq '.cs' -and $name -notmatch $drawing) { continue }
            if ($area -eq 'service' -and $file.Name -match '^(test_|check_deploy\.)') { continue }
            if ($part -eq 'build') {
                # A patch bump alone does not change the compiler inputs of the web engine.
                $hash = Get-TextHash ([IO.File]::ReadAllText($file.FullName) -replace '<WimpeltalVersionPatch>\d+</WimpeltalVersionPatch>', '')
            } elseif ($part -eq 'package') {
                # Only the steps that shape the package, not the order of builds and tests.
                $text = [IO.File]::ReadAllText($file.FullName).Replace("`r", '')
                $from = $text.IndexOf('$www = Join-Path $build'); $to = $text.IndexOf('# --- Test gate:')
                if ($from -lt 0 -or $to -lt $from) { throw 'Publish-Web.ps1: Abschnitt für den Testbereich nicht gefunden' }
                $hash = Get-TextHash $text.Substring($from, $to - $from)
            } else { $hash = Get-SourceHash $file.FullName }
            "$name $hash"
        }
    }
    $areaCache[$area] = Get-TextHash ((@($lines) + @($webFiles[$area]) | Sort-Object -CaseSensitive -Unique) -join "`n")
    return $areaCache[$area]
}
# Include local Python imports, including helpers of helpers (for instance
# coop_wait -> multi_four -> keyboard_viewport). Only inspect source, never import it.
function Get-WebTestFiles([string]$test, [hashtable]$seen) {
    if ($seen.ContainsKey($test)) { return }
    $seen[$test] = $true
    $path = Join-Path $PSScriptRoot "Wimpeltal.Test/Web/$test.py"
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { return }
    "$test.py $(Get-SourceHash $path)"
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText($path), '(?m)^[ \t]*(?:from[ \t]+(\w+)[ \t]+import\b|import[ \t]+(\w+))')) {
        Get-WebTestFiles ($match.Groups[1].Value + $match.Groups[2].Value) $seen
    }
}
# Fingerprint of one test, or nothing if it always runs.
function Get-TestInputs([string]$test, [string]$browser) {
    $areas = if ($testAreas.ContainsKey("$test $browser")) { $testAreas["$test $browser"] } else { $testAreas[$test] }
    if (!$areas) { return $null }
    $areas = @('harness') + $areas
    if ($test -ne 'guard_selftest') { $areas += 'shared' }
    if ($test -notin 'guard_selftest', 'report_order') { $areas += 'engine' }
    $parts = @($areas | Sort-Object -Unique | ForEach-Object { Get-AreaHash $_ })
    $parts += @(Get-WebTestFiles $test @{})
    return (Get-TextHash ($parts -join ' ')).Substring(0, 24)
}
# Page, engine and service must speak of the same newest rules, or online matches keep the old ones.
function Assert-Ruleset {
    $found = foreach ($place in @(('Wimpeltal.Core/OnlineMatch.cs', 'const int CurrentRuleset = (\d+)'), ('Hosting/rooms.py', '(?m)^RULESET = (\d+)'),
            ('Wimpeltal.Web/wwwroot/multiplayer.js', 'maxRuleset:(\d+)'))) {
        $match = [regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot $place[0])), $place[1])
        if (!$match.Success) { throw "Regelnummer nicht gefunden: $($place[0])" }
        [pscustomobject]@{ File = $place[0]; Rule = $match.Groups[1].Value }
    }
    if (@($found.Rule | Sort-Object -Unique).Count -ne 1) { throw "Regelnummern verschieden: $(($found | ForEach-Object { "$($_.File) $($_.Rule)" }) -join ', ')" }
}
function Get-CSharpInputs { return (Get-TextHash ((Get-AreaHash 'simulation') + (Get-AreaHash 'csharp'))).Substring(0, 24) }
# Results of the latest receipts: fingerprint and the version that really ran the test.
function Get-PassedTests([string[]]$ReceiptRoot = @((Join-Path $PSScriptRoot 'publish'))) {
    $passed = @{}
    $receipts = foreach ($folder in $ReceiptRoot) {
        Get-ChildItem -LiteralPath $folder -Filter 'test-receipt-*.json' -File -ErrorAction SilentlyContinue
    }
    foreach ($old in $receipts | Sort-Object LastWriteTimeUtc, FullName | Select-Object -Last 20) {
        try { $receipt = Get-Content -LiteralPath $old.FullName -Raw | ConvertFrom-Json } catch { continue }
        if ($receipt.csharp.failed) {
            $passed.Remove("csharp|$($receipt.csharp.inputs)")
            continue
        }
        if ($receipt.csharp.passed) { $passed["csharp|$($receipt.csharp.inputs)"] = $receipt.csharp.testedWith }
        if (!$receipt.package.buildJsonMatches -or !$receipt.package.contentSha256 -or
            'aot' -notin $receipt.package.runtimes -or 'lite' -notin $receipt.package.runtimes -or
            'tablet' -notin $receipt.package.runtimes -or ($receipt.verdict -eq 'partial' -and !$receipt.fromPublish)) { continue }
        foreach ($r in $receipt.results) {
            if (!$r.inputs) { continue }
            $key = "$($r.test)|$($r.browser)|$($r.profile)|$($r.inputs)"
            if ($r.result -in 'passed', 'unchanged') {
                $passed[$key] = if ($r.result -eq 'unchanged') { $r.testedWith } else { $receipt.package.version }
            } else {
                # A failed rerun must not fall back to an older green receipt.
                $passed.Remove($key)
            }
        }
        if ($receipt.csharp.inputs) { $passed["csharp|$($receipt.csharp.inputs)"] = $receipt.csharp.testedWith }
    }
    return $passed
}
