param(
    [string]$Dotnet = $(if ($env:WIMPELTAL_DOTNET) { $env:WIMPELTAL_DOTNET } else { 'dotnet' }),
    # Name, path of esbuild(.exe) or a folder that contains it (e.g. node_modules\esbuild).
    [string]$Esbuild = $(if ($env:WIMPELTAL_ESBUILD) { $env:WIMPELTAL_ESBUILD } else { 'esbuild' }),
    [switch]$Aot,
    # Build and test in a private folder. Never swap publish/web or write a release zip.
    [switch]$Prepare,
    [ValidateSet('web', 'web-il', 'web-aot')]
    [string]$Target = 'web',
    # Build the complete package (with lite\ for -Aot) into this folder instead of
    # publish\<Target>. publish\web stays untouched. The zip goes next to the folder.
    [string]$Output,
    # Plain developer build with -Aot even if esbuild, FFmpeg or Node.js are missing.
    # The result is NOT a release (unbundled JS, no mobile variants, no lite\, no zip).
    [switch]$AllowMissingTools,
    # Rebuild a version whose package zip already exists / replace a non-empty -Output.
    [switch]$Force,
    # Run the test gate (C# suite, then the web gate set) also without -Aot.
    [switch]$Test,
    # Compile everything from scratch instead of reusing unchanged compiler output.
    [switch]$CleanBuild,
    # Skip the test gate that -Aot releases run by default.
    [switch]$SkipTests,
    # Run every test, also those whose source files did not change since they last passed.
    [switch]$AllTests,
    # Rows of the web gate that run at the same time (Test-Web.ps1 -Jobs).
    # 0 = chosen from the free memory.
    [ValidateRange(0, 12)][int]$TestJobs = 0,
    # Do not write the package zip and its .sha256 (they are written for -Aot only).
    [switch]$NoZip,
    # --- Test hooks for Wimpeltal.Test/Web/publish_guards.py, not for releases ---
    # A publish folder other than .\publish (the guards are tested on a fake one).
    [Parameter(DontShow)][string]$PublishRoot,
    # Take this already published wwwroot instead of running dotnet publish
    # (also as lite\ for -Aot); skips the assembly version check.
    [Parameter(DontShow)][string]$TestPrebuilt,
    # Fail on purpose at one step: AfterStage, Gate or RemovePrevious.
    [Parameter(DontShow)][ValidateSet('', 'AfterStage', 'Gate', 'RemovePrevious')][string]$TestFault = ''
)

$ErrorActionPreference = 'Stop'
$artifacts = Join-Path ([IO.Path]::GetTempPath()) "wimpeltal-web-$([guid]::NewGuid().ToString('N'))"
$project = Join-Path $PSScriptRoot 'Wimpeltal.Web/Wimpeltal.Web.csproj'
$build = Join-Path $artifacts 'publish'
$sourceRoot = $PSScriptRoot.Replace('=', '==').Replace(',', ',,')
$publish = if ($PublishRoot) { [IO.Path]::GetFullPath($PublishRoot) } else { Join-Path $PSScriptRoot 'publish' }
function Get-ProjectVersion {
    $props = ([xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup
    return "$($props.WimpeltalVersionMajor).$($props.WimpeltalVersionMinor).$($props.WimpeltalVersionPatch)"
}
$version = Get-ProjectVersion
. (Join-Path $PSScriptRoot 'web-cache.ps1')
$preparation = Get-WebPreparationRoot
$history = @($publish)
if ($Prepare) {
    if ($Output -or $PublishRoot -or $TestPrebuilt -or $TestFault -or $Target -ne 'web' -or $SkipTests -or $AllowMissingTools) {
        throw '-Prepare benötigt ein vollständiges, geprüftes Webpaket im lokalen Vorbereitungspfad.'
    }
    $Aot = $true
    $NoZip = $true
    $publish = $preparation
}
$usePreparation = $Aot -and $Target -eq 'web' -and !$PublishRoot -and !$TestFault -and !$TestPrebuilt -and !$SkipTests -and !$AllowMissingTools
if ($usePreparation) { $history += $preparation }

# --- Where the package goes, decided before the slow build ---------------------
if ($Output) {
    $destination = [IO.Path]::GetFullPath($Output).TrimEnd('\', '/')
    $live = [IO.Path]::GetFullPath((Join-Path $publish 'web')).TrimEnd('\', '/')
    if ($destination -eq $live -or $destination.StartsWith($live + [IO.Path]::DirectorySeparatorChar) -or
        $live.StartsWith($destination + [IO.Path]::DirectorySeparatorChar)) {
        throw "-Output darf publish\web weder sein noch enthalten. Für das Live-Paket den Standardaufruf ohne -Output verwenden."
    }
    if ((Test-Path -LiteralPath $destination) -and (Get-ChildItem -LiteralPath $destination -Force | Select-Object -First 1) -and !$Force) {
        throw "Das Ausgabeziel ist nicht leer: $destination (mit -Force ersetzen)."
    }
    $stageParent = Split-Path -Parent $destination
    $zipFolder = $stageParent
} else {
    $destination = Join-Path $publish $Target
    $stageParent = $publish
    $zipFolder = $publish
}
# A complete release always carries the lite runtime; the comparison targets
# web-il and web-aot keep their old, smaller shape.
$complete = [bool]$Output -or $Target -eq 'web'
$withLite = $Aot -and $complete
$writeZip = $Aot -and $complete -and !$NoZip
$runGate = ($Test -or $Aot) -and !$SkipTests
if ($runGate) { . (Join-Path $PSScriptRoot 'test-areas.ps1'); Assert-Ruleset }
$zipName = "Wimpeltal-Web-$version.zip"

# Two different packages once carried the same number (2.3.49). A version that
# already has a package zip is taken, for a new zip and for the live folder.
$taken = @((Join-Path $zipFolder $zipName), (Join-Path $publish $zipName)) | Select-Object -Unique |
    Where-Object { Test-Path -LiteralPath $_ }
$replacesLive = !$Output -and $Target -eq 'web'
if ($taken -and ($writeZip -or $replacesLive) -and !$Force) {
    throw "Für Version $version gibt es schon ein Paket ($($taken -join ', ')). Version in Directory.Build.props erhöhen oder bewusst -Force angeben."
}

# publish\web is what the owner uploads. It is replaced only by a package that
# is at least as good: a release (-Aot with all tools, so with lite\) that passed
# the test gate. A lesser package (plain run, -SkipTests, missing tools) may
# replace only a folder that is not a release itself; otherwise -Force, or
# -Output / -Target web-il for a side build. Checked before the slow build and
# again right before the swap (another run may have finished meanwhile).
function Test-ReleaseFolder([string]$folder) {
    if (!(Test-Path -LiteralPath $folder -PathType Container)) { return $false }
    $info = Join-Path $folder 'build.json'
    if (Test-Path -LiteralPath $info -PathType Leaf) {
        try { return [bool](Get-Content -LiteralPath $info -Raw | ConvertFrom-Json).release } catch { return $true }
    }
    # Packages without build.json (before 2.3.77): a release carried lite\.
    return Test-Path -LiteralPath (Join-Path $folder 'lite/_framework') -PathType Container
}
function Assert-NotLesser([string]$when) {
    if (!$replacesLive -or $Force) { return }
    $lesser = !($Aot -and $runGate -and $missing.Count -eq 0)
    if ($lesser -and (Test-ReleaseFolder $destination)) {
        throw "publish\web enthält ein Release-Paket ($when geprüft). Ein Lauf ohne -Aot, ohne Testgate oder ohne alle Werkzeuge ersetzt es nicht. Für einen Vergleich -Output <Ordner> oder -Target web-il nutzen, zum bewussten Ersetzen -Force."
    }
}

# --- Build tools: a release must not degrade silently --------------------------
function Resolve-Tool([string]$spec, [string]$exe) {
    if (!$spec) { return $null }
    if (Test-Path -LiteralPath $spec -PathType Container) {
        # e.g. node_modules\esbuild: the native binary sits in node_modules\@esbuild\<platform>.
        $roots = @((Resolve-Path -LiteralPath $spec).Path)
        $sibling = Join-Path (Split-Path -Parent $roots[0]) '@esbuild'
        if (Test-Path -LiteralPath $sibling) { $roots += $sibling }
        foreach ($root in $roots) {
            $found = Get-ChildItem -LiteralPath $root -Recurse -Filter $exe -File -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($found) { return $found.FullName }
        }
        return $null
    }
    if (Test-Path -LiteralPath $spec -PathType Leaf) { return (Resolve-Path -LiteralPath $spec).Path }
    $command = Get-Command $spec -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    return $null
}
function Get-ToolVersion([string]$path, [string[]]$arguments) {
    if (!$path) { return $null }
    try {
        $global:LASTEXITCODE = 0
        $text = (& $path @arguments 2>&1 | Select-Object -First 1) -as [string]
        if ($LASTEXITCODE -or !$text) { return $null }
        return $text.Trim()
    } catch { return $null }
}
$bundlerPath = Resolve-Tool $Esbuild 'esbuild.exe'
$encoderPath = Resolve-Tool 'ffmpeg' 'ffmpeg.exe'
$nodePath = Resolve-Tool 'node' 'node.exe'
$tools = [ordered]@{
    dotnet = Get-ToolVersion $Dotnet @('--version')
    esbuild = Get-ToolVersion $bundlerPath @('--version')
    ffmpeg = Get-ToolVersion $encoderPath @('-hide_banner', '-version')
    node = Get-ToolVersion $nodePath @('--version')
}
if ($tools.ffmpeg) { $tools.ffmpeg = $tools.ffmpeg -replace '^ffmpeg version (\S+).*$', '$1' }
if (!$tools.dotnet) { throw ".NET SDK nicht ausführbar: $Dotnet" }
$missing = @()
if (!$tools.esbuild) { $missing += "esbuild (-Esbuild '$Esbuild')"; $bundlerPath = $null }
if (!$tools.ffmpeg) { $missing += 'ffmpeg'; $encoderPath = $null }
if (!$tools.node) { $missing += 'node'; $nodePath = $null }
Assert-NotLesser 'vor dem Build'
if ($Aot -and $missing) {
    if (!$AllowMissingTools) {
        throw "Release-Build (-Aot) ohne $($missing -join ', '). Es entstünde ein ungebündeltes Paket ohne Handy-Varianten und ohne lite\. Werkzeug bereitstellen bzw. -Esbuild <Pfad> angeben, oder bewusst -AllowMissingTools für einen Entwickler-Build."
    }
    Write-Warning "Entwickler-Build ohne $($missing -join ', '): KEIN Release-Paket (kein lite\, kein Zip)."
    $withLite = $false
    $writeZip = $false
}

# --- Build ---------------------------------------------------------------------
# Use -Target web-aot or web-il for a side-by-side comparison without replacing the live preview.
# The lite runtime and the C# suite run beside the main build. Each has its own
# artifacts folder. With little memory they wait for the main build instead.
$freeGb = try { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB } catch { 0 }
$sideBySide = $freeGb -ge 7
$parallelTablet = $freeGb -ge 20 -and [Environment]::ProcessorCount -ge 8
$clock = [Diagnostics.Stopwatch]::StartNew()
$steps = [ordered]@{}
$liteBuild = Join-Path $artifacts 'lite-publish'
# The engine is compiled without the patch number. Global.UseReleaseVersion reads it
# from the page, so a release that only changes the interface compiles nothing.
$engineNumber = '-p:WimpeltalVersionPatch=0'
$engineVersion = [version]"$(([version]$version).ToString(2)).0.0"
# Compiler output is kept between runs, so that only changed assemblies are compiled
# to WebAssembly again (most of the build time is the unchanged .NET library).
# One folder per SDK and project setup. A second build at the same time, or
# -CleanBuild, uses its own fresh folder. The published files are always new.
$objects = $artifacts
$cacheLock = $null
$preparationLock = $null
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
try {
$prepared = $null
if ($usePreparation) {
    [IO.Directory]::CreateDirectory($preparation) | Out-Null
    $lockFile = Join-Path $preparation 'prepare.lock'
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while (!$preparationLock) {
        try { $preparationLock = [IO.File]::Open($lockFile, 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] {
            if ($Prepare -or $wait.Elapsed.TotalMinutes -gt 45) { throw 'Webvorbereitung bereits aktiv.' }
            if ($wait.Elapsed.TotalSeconds -lt 1) { Write-Host 'Warte auf laufende Webvorbereitung …' }
            Start-Sleep -Seconds 2
        }
    }
    if (!$Force -and $writeZip -and (Test-Path -LiteralPath (Join-Path $zipFolder $zipName))) { throw "Version $version ist bereits gebaut." }
    $inputs = Get-WebInputs
    $identity = $inputs.source + '|' + (Get-Command $Dotnet).Source + '|' + ($tools | ConvertTo-Json -Compress)
    if (!$CleanBuild -and !$AllTests) { $prepared = Get-PreparedWeb $preparation $identity $version }
    if ($prepared -and $Prepare) { Write-Host "Version $version ist bereits vorbereitet und geprüft."; return }
    # Invalidate before any rerun, including a failed -AllTests or -CleanBuild.
    if (!$prepared) { [IO.File]::Delete((Join-Path $preparation 'ready.json')) }
}
$stage = Join-Path $stageParent "web-$([guid]::NewGuid().ToString('N')).stage"
$previous = "$stage.previous"
$gateFailed = $null
try {
if ($prepared) {
    Write-Host "Übernehme die geprüfte Webvorbereitung $version."
    [IO.Directory]::CreateDirectory($stageParent) | Out-Null
    Copy-Item -LiteralPath (Join-Path $preparation 'web') -Destination $stage -Recurse
    $contentHash = & py -E -X utf8 (Join-Path $PSScriptRoot 'Wimpeltal.Test/Web/harness.py') hash $stage
    if ($LASTEXITCODE -or $contentHash -ne $prepared.package.contentSha256) { throw 'Abweichende Paketkopie.' }
    $record = $prepared
    $gateExit = 0
    $fileCount = (Get-Content -LiteralPath (Join-Path $stage 'build.json') -Raw | ConvertFrom-Json).files
    $steps['prepared'] = [math]::Round($clock.Elapsed.TotalSeconds)
} else {

if (!$CleanBuild -and !$TestPrebuilt) {
    $setup = @((Get-Command $Dotnet).Source, (& $Dotnet --version), [bool]$Aot) + @(
        Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -Depth 1 -File -Include '*.csproj', '*.aotprofile', 'Directory.*.targets', 'global.json', 'nuget.config' |
            Sort-Object FullName | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash })
    $key = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($setup -join '|'))).Substring(0, 16)
    $cacheRoot = Join-Path $env:LOCALAPPDATA 'Wimpeltal-Build'
    $null = New-Item -ItemType Directory -Path (Join-Path $cacheRoot $key) -Force
    try {
        $cacheLock = [IO.File]::Open((Join-Path $cacheRoot "$key.lock"), 'OpenOrCreate', 'ReadWrite', 'None')
        $objects = Join-Path $cacheRoot $key
    } catch { Write-Host 'Zwischenspeicher belegt (anderer Build läuft): baue in einem eigenen Ordner.' }
}
# The compiler compares file dates only. A copied source keeps its old date, and the cache
# then keeps old texts or old code. Whenever a content differs from the last complete build,
# both own assemblies and all language files are made anew. The libraries stay compiled.
$builtFrom = Join-Path $objects 'built-from.txt'
$sourcesNow = if (!$TestPrebuilt) { (Get-WebInputs).runtime }
if ($cacheLock -and !((Test-Path -LiteralPath $builtFrom) -and [IO.File]::ReadAllText($builtFrom) -ceq $sourcesNow)) {
    [IO.File]::Delete($builtFrom)
    foreach ($root in $objects, (Join-Path $objects 'lite-build'), (Join-Path $objects 'tablet-build')) {
        foreach ($old in "$root/obj/Wimpeltal.Core/release", "$root/bin/Wimpeltal.Core", "$root/bin/Wimpeltal.Web") {
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
        }
        foreach ($old in "$root/obj/Wimpeltal.Web/release/Wimpeltal.Web.dll", "$root/obj/Wimpeltal.Web/release/Wimpeltal.Web.pdb") { if (Test-Path -LiteralPath $old) { [IO.File]::Delete($old) } }
    }
}
$liteArtifacts = Join-Path $objects 'lite-build'
function Get-LiteArguments {
    return @('publish', $project, '-c', 'Release', '--artifacts-path', $liteArtifacts, '-o', $liteBuild, $engineNumber,
        '-p:RunAOTCompilation=false', '-p:WasmBuildNative=true', '-p:WasmEnableSIMD=false', '-p:WasmEnableExceptionHandling=false',
        '-p:DebugType=None', '-p:DebugSymbols=false', "-p:PathMap=$sourceRoot=/_/wimpeltal")
}
# iPads: only the methods recorded in real games are compiled (tablet-*.aotprofile, Record-Tablet.ps1),
# the rest stays interpreted. Smaller than the full runtime, far less work than Lite.
$tabletBuild = Join-Path $artifacts 'tablet-publish'
$tabletArtifacts = Join-Path $objects 'tablet-build'
$tabletProfile = Join-Path $PSScriptRoot 'Wimpeltal.Web/tablet-*.aotprofile'
function Get-TabletArguments {
    return @('publish', $project, '-c', 'Release', '--artifacts-path', $tabletArtifacts, '-o', $tabletBuild, $engineNumber,
        '-p:RunAOTCompilation=true', "-p:WasmAotProfilePath=$tabletProfile",
        '-p:DebugType=None', '-p:DebugSymbols=false', "-p:PathMap=$sourceRoot=/_/wimpeltal")
}
function Start-Side([string]$name, [string[]]$arguments) {
    $null = New-Item -ItemType Directory -Path $artifacts -Force
    $psi = [Diagnostics.ProcessStartInfo]::new((Get-Command $Dotnet).Source)
    foreach ($a in $arguments) { $psi.ArgumentList.Add($a) }
    $psi.WorkingDirectory = $PSScriptRoot
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($psi)
    $children.Add($process)
    $side = [pscustomobject]@{ Name = $name; Process = $process; Watch = [Diagnostics.Stopwatch]::StartNew()
        Out = $process.StandardOutput.ReadToEndAsync(); Err = $process.StandardError.ReadToEndAsync() }
    if (!$sideBySide) { $process.WaitForExit() }
    return $side
}
function Wait-Side($side) {
    $side.Process.WaitForExit()
    $text = $side.Out.Result + $side.Err.Result
    [IO.File]::WriteAllText((Join-Path $artifacts "$($side.Name).log"), $text)
    $steps[$side.Name] = [math]::Round(($side.Process.ExitTime - $side.Process.StartTime).TotalSeconds)
    if ($side.Process.ExitCode) { Write-Host (($text -split "`r?`n" | Where-Object { $_ -match 'error|Fehler|Failed|\[FAIL\]' } | Select-Object -First 25) -join "`n") }
    else { Write-Host (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 1)) }
    return $side.Process.ExitCode
}
$liteSide = $null
$tabletSide = $null
$testSide = $null
$testArguments = @('test', (Join-Path $PSScriptRoot 'Wimpeltal.Test/Wimpeltal.Test.csproj'), '-c', 'Release', '--artifacts-path', (Join-Path $objects 'tests'))
if ($runGate) {
    . (Join-Path $PSScriptRoot 'test-areas.ps1')
    $csharpInputs = Get-CSharpInputs
    $csharpBefore = if (!$AllTests) { (Get-PassedTests -ReceiptRoot $history)["csharp|$csharpInputs"] }
    if ($csharpBefore) { Write-Host "C#-Tests: Quellen unverändert seit $csharpBefore, nicht wiederholt." }
}
if ($runGate -and !$csharpBefore) {
    # Same trap with file dates as above: tests must never run on old code.
    foreach ($old in (Join-Path $objects 'tests/bin'), (Join-Path $objects 'tests/obj')) {
        if (Test-Path -LiteralPath $old) { Get-ChildItem -LiteralPath $old -Recurse -Directory -Filter 'release' | Remove-Item -Recurse -Force }
    }
}
if ($runGate -and !$csharpBefore -and !$TestPrebuilt -and $sideBySide) { $testSide = Start-Side 'csharp' $testArguments }
$extra = @()
if ($Aot) { $extra = @('-p:RunAOTCompilation=true') }
$outputStore = if ($cacheLock -and $usePreparation) { Join-Path $objects 'web-output' }
$reuseMain = $outputStore -and (Restore-WebOutput $outputStore 'main' $inputs.main $build)
$reuseLite = $outputStore -and (Restore-WebOutput $outputStore 'lite' $inputs.runtime (Join-Path $liteBuild 'wwwroot/_framework'))
$reuseTablet = $outputStore -and (Restore-WebOutput $outputStore 'tablet' $inputs.runtime (Join-Path $tabletBuild 'wwwroot/_framework'))
if ($TestPrebuilt) {
    $null = New-Item -ItemType Directory -Path $build -Force
    Copy-Item -LiteralPath ([IO.Path]::GetFullPath($TestPrebuilt)) -Destination (Join-Path $build 'wwwroot') -Recurse
} else {
    if ($withLite -and $sideBySide -and !$reuseLite) { $liteSide = Start-Side 'lite' (Get-LiteArguments) }
    if ($withLite -and $parallelTablet -and !$reuseTablet) { $tabletSide = Start-Side 'tablet' (Get-TabletArguments) }
    if (!$reuseMain) {
        $mainWatch = [Diagnostics.Stopwatch]::StartNew()
        & $Dotnet publish $project @extra -c Release --artifacts-path $objects -o $build $engineNumber -p:DebugType=None -p:DebugSymbols=false "-p:PathMap=$sourceRoot=/_/wimpeltal"
        if ($LASTEXITCODE) {
            throw "Der Web-Build ist fehlgeschlagen (Exitcode $LASTEXITCODE)."
        }
        $steps['main'] = [math]::Round($mainWatch.Elapsed.TotalSeconds)
    }
}

# Keep the compact runtime separate from the AOT build, including the linker cache.
# Only one runtime is requested per visit. Do not duplicate the game assets.
if ($withLite) {
    # Relink the interpreter for older tablet browsers. The prebuilt runtime
    # contains v128 instructions even when the game is compiled without AOT.
    if ($TestPrebuilt) { $liteBuild = $build } else {
        $code = 0
        if (!$reuseLite) {
            if (!$liteSide) { $liteSide = Start-Side 'lite' (Get-LiteArguments) }
            $code = Wait-Side $liteSide
            if ($code) { throw "Lite-Build fehlgeschlagen (Exitcode $code)." }
        }
        if (!$reuseTablet) {
            if (!$tabletSide) { $tabletSide = Start-Side 'tablet' (Get-TabletArguments) }
            $code = Wait-Side $tabletSide
        }
        $sizes = foreach ($folder in $tabletBuild, $liteBuild) {
            if ($code) { 0 } else { (Get-ChildItem -LiteralPath (Join-Path $folder 'wwwroot/_framework') -Filter 'dotnet.native.*.wasm' | Measure-Object Length -Sum).Sum }
        }
        # Without a matching profile the compiler would silently leave everything interpreted.
        if ($code -or $sizes[0] -lt 1.5 * $sizes[1]) {
            throw "Tablet-Build fehlgeschlagen (Exitcode $code, Laufzeit $($sizes[0]) Bytes)."
        }
    }
}
# Reject a mixed release if the project version changed between the two publishes.
if ((Get-ProjectVersion) -ne $version) { throw "Directory.Build.props wurde während des Builds geändert. Bitte neu bauen." }
$runtimeRoots = @(if (!$TestPrebuilt -and !$reuseMain) { $objects })
if ($withLite -and !$TestPrebuilt) {
    if (!$reuseLite) { $runtimeRoots += $liteArtifacts }
    if (!$reuseTablet) { $runtimeRoots += $tabletArtifacts }
}
foreach ($root in $runtimeRoots) {
    foreach ($projectName in 'Wimpeltal.Web','Wimpeltal.Core') {
        $assembly = Join-Path $root "bin/$projectName/release/$projectName.dll"
        $actual = [Reflection.AssemblyName]::GetAssemblyName($assembly).Version
        if ($actual -ne $engineVersion) {
            throw "Versionskonflikt bei $assembly ($actual statt $engineVersion). Bitte neu bauen."
        }
    }
}
if ($cacheLock -and !$reuseMain -and !$reuseLite -and !$reuseTablet -and $withLite) {
    if ($sourcesNow -ne (Get-WebInputs).runtime) { throw 'Quellen während der Übersetzung geändert. Bitte neu bauen.' }
    [IO.File]::WriteAllText($builtFrom, $sourcesNow)
}
if ($outputStore -and !($reuseMain -and $reuseLite -and $reuseTablet)) {
    $after = Get-WebInputs
    if ($inputs.main -ne $after.main) { throw 'Quellen während der Übersetzung geändert. Kein Cache geschrieben.' }
    if (!$reuseMain) { Save-WebOutput $outputStore 'main' $inputs.main $build }
    if (!$reuseLite) { Save-WebOutput $outputStore 'lite' $inputs.runtime (Join-Path $liteBuild 'wwwroot/_framework') }
    if (!$reuseTablet) { Save-WebOutput $outputStore 'tablet' $inputs.runtime (Join-Path $tabletBuild 'wwwroot/_framework') }
}
$www = Join-Path $build 'wwwroot'
$strictUtf8 = [Text.UTF8Encoding]::new($false, $true)
foreach ($file in Get-ChildItem -LiteralPath $www -File | Where-Object Extension -in '.js','.css','.html') {
    $sourceText = [IO.File]::ReadAllText($file.FullName, $strictUtf8)
    if ($sourceText.Contains([char]0xfffd) -or $sourceText -match '\u00c3[\u0080-\u00bf]') {
        throw "Broken Unicode in $($file.Name)"
    }
}
$requiredAssets = 'sw.js', 'diagnose.html', 'privacy.html', 'LICENSE.txt', 'wimpeltal.webmanifest', 'icon-48.png', 'icon-180.png', 'icon-192.png', 'icon-512.png', 'icon-maskable-512.png', 'menu-valley.js', 'online-saves.js', 'friends.js', 'friends-ui.js', 'direct-chat.js', 'friends.css', 'intro.js', 'advisor.js', 'advisor.css', 'advisor.webp', 'advisor-panel.js', 'advisor-labels.js', 'multiplayer.css', 'multiplayer-ui.js', 'multiplayer.js', 'production-guide.css', 'production-guide.js', 'skiff.js', 'game-config.json', 'storage.js', 'locales.js', 'wimpeltal.css', 'wimpeltal.js', 'render-budget.js', 'title-bough.svg', 'menu-landscape.webp', 'menu-walkers.webp', 'main-castle.webp', 'birch.webp', 'windmill.webp', 'watch-hut.webp', 'buildings-tavern.webp', 'monuments.webp', 'terrain-materials.webp', 'buildings-civic.webp',
    'buildings-frontier.webp', 'buildings-trades.webp',
    'menu-icons.webp', 'menu-emblems.webp', 'hud-survey.webp', 'hud-military.webp', 'forest-stone.webp',
    'goods.webp', 'settlement-markers.webp', 'workers-directions.webp', 'workers-turn.webp', 'player-portraits.webp', 'scaffolds.js', 'building-stages.js', 'landmarks.js', 'birds.js', 'squirrel.js', 'geologist.js', 'professions-alternate.webp', 'professions.webp', 'bow-portraits.webp', 'bow-galleries.webp', 'bowyer.webp',
    'audio/talwind.mp3', 'audio/muehlbach.mp3', 'audio/marktsonntag.mp3', 'audio/abendrot.mp3',
    'audio/kornwind.mp3', 'audio/weiden.mp3', 'audio/zunft.mp3', 'audio/burgwacht.mp3', 'audio/wirtshaus.mp3', 'audio/wachtausch.mp3', 'audio/obstgarten.mp3', 'duel-craft.wav', 'fanfare.mp3', 'fireworks.mp3'
$requiredAssets += "intro/landscape-phone.mp4","art/siege-ui.webp","art/sea-houses.webp","art/sea-works.webp","art/sea-stages.webp","art/ship-ui.webp","art/ship-raid.webp","art/siege-attack.svg","art/siege-cut.svg","art/siege-watch.svg","art/tribock.webp","result-storm.webp"
foreach ($shape in 'landscape','portrait') {
    foreach ($quality in 'low','high') { $requiredAssets += "intro/$shape-$quality.mp4" }
}
$advisorLanguages = 'de','en','it','fr','es','nl','pt','pl','zh','hi','ar'
$advisorTakes = (Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $www 'advisor-de.json') | ConvertFrom-Json -AsHashtable).Keys
foreach ($language in $advisorLanguages) {
    $requiredAssets += "advisor-$language.json"
    foreach ($step in 'castle','lumberjack','road','sawmill','stonecutter','hut','chains','outlook','farewell') {
        $requiredAssets += "audio/advisor/$language/tutorial/$step.mp3"
    }
    $captions = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $www "advisor-$language.json") | ConvertFrom-Json -AsHashtable
    foreach ($key in $advisorTakes) {
        if ($key -cnotmatch '^[a-zA-Z]+[0-9]*$' -or !$captions[$key]) { throw "Fehlender Beratertext $language/$key" }
        # No recordings yet, text only (see 'silent' in advisor-panel.js).
        if ($key -notin 'show','close','megaJam','tribockGoods','tribockTrees','seaHarbour','seaCoast','seaSite','seaYard','seaOrder','seaWaitBoards','seaWaitSteel','seaLaunch','seaFirst','seaVoyage','seaVoyageShip','seaVoyageStone','seaBump','seaBeyond','seaFull','seaEmpty','seaQueue','seaAlly','seaStranded','seaLand','seaTribock') { $requiredAssets += "audio/advisor/$language/$key.mp3" }
    }
}
foreach ($asset in $requiredAssets) {
    if (!(Test-Path -LiteralPath (Join-Path $www $asset) -PathType Leaf)) {
        throw "Web-Datei fehlt im Paket: $asset"
    }
}
# build.json is written by this script below; a copy in the source tree would be stale.
$unexpected = Get-ChildItem -LiteralPath $www -File -Recurse -Force | Where-Object {
    $relative = $_.FullName.Substring($www.Length + 1).Replace('\','/')
    $name = $_.Name -replace '\.(br|gz)$', ''
    $name -notmatch '\.(html|css|js|json|wasm)$' -and $name -notmatch '^icudt_.*\.dat$' -and
        ($relative -replace '\.(br|gz)$', '') -notin $requiredAssets -or
        $name -match '^(bass|glfw|Silk\.NET\.|Wimpeltal\.(Audio|Network|Renderer|Test)\.)' -or
        ($relative -replace '\.(br|gz)$', '') -eq 'build.json'
}
if ($unexpected) { throw "Unerwartete Dateien im öffentlichen Web-Paket: $($unexpected.Name -join ', ')" }

$null = New-Item -ItemType Directory -Path $stageParent -Force
Copy-Item -LiteralPath $www -Destination $stage -Recurse
if ($TestFault -eq 'AfterStage') { throw "Testfehler nach dem Anlegen der Stage." }
function Write-Compressed([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    foreach ($extension in 'br','gz') {
        $output = [IO.File]::Create("$path.$extension")
        try {
            $level = [IO.Compression.CompressionLevel]::Optimal
            $stream = if ($extension -eq 'br') { [IO.Compression.BrotliStream]::new($output, $level) }
                      else { [IO.Compression.GZipStream]::new($output, $level) }
            try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
        } finally { $output.Dispose() }
    }
}
# Bundle only the public entry graph. The early language loader and the
# separately importable storage and wildlife modules must remain singletons.
if ($bundlerPath) {
    $bundle = Join-Path $artifacts 'wimpeltal.js'
    & $bundlerPath (Join-Path $www 'wimpeltal.js') --bundle --format=esm --target=chrome89,firefox89 `
        --tree-shaking=true --minify-syntax --minify-whitespace --external:./storage.js `
        --external:./language.js --external:./locales.js --external:./squirrel.js --external:./advisor-panel.js "--outfile=$bundle"
    if ($LASTEXITCODE) { throw "JavaScript-Bundle fehlgeschlagen." }
    foreach ($module in Get-ChildItem -LiteralPath $stage -Filter '*.js' -File) {
        # sw.js is the offline worker: a file of its own, never part of the bundle.
        if ($module.Name -in 'storage.js','language.js','locales.js','squirrel.js','intro.js','advisor-panel.js','diagnostics.js','sw.js') { continue }
        foreach ($suffix in '','.br','.gz') {
            $path = $module.FullName + $suffix
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
        }
    }
    # What stays a file of its own must not ask for a module that only lives in the bundle.
    foreach ($module in Get-ChildItem -LiteralPath $stage -Filter '*.js' -File | Where-Object Name -ne 'wimpeltal.js') {
        foreach ($import in [regex]::Matches([IO.File]::ReadAllText($module.FullName), '(?:from\s*|import\s*\(?\s*)["'']\./([\w-]+\.js)["'']')) {
            if (!(Test-Path -LiteralPath (Join-Path $stage $import.Groups[1].Value))) { throw "$($module.Name) laedt $($import.Groups[1].Value), das es im Paket nicht gibt." }
        }
    }
    $entry = Join-Path $stage 'wimpeltal.js'
    Copy-Item -LiteralPath $bundle -Destination $entry
    Write-Compressed $entry
}
$index = Join-Path $stage 'index.html'
$html = [IO.File]::ReadAllText($index)
# Every full-size art sheet is requested as name.webp?art=<content hash> (wimpeltal.js
# reads the manifest "full-art"; the compact variants keep compact/name.webp?v=<hash>).
# A changed image gets a new address, so hosts may cache both sizes for a year.
# The hand-counted ?art=25/38/75 of a plain developer run remain the fallback.
function Get-FullArt {
    $sheets = [ordered]@{}
    foreach ($sheet in Get-ChildItem -LiteralPath $stage -File -Filter '*.webp' | Sort-Object Name) {
        $sheets[$sheet.Name] = (Get-FileHash -LiteralPath $sheet.FullName -Algorithm SHA256).Hash.Substring(0,16)
    }
    return $sheets
}
$fullArt = Get-FullArt
# Sheets addressed here in HTML and CSS; prepare-crops.mjs later rewrites goods.webp,
# so the manifest itself is written at the end and these must not change until then.
$artInPage = @{}
function Set-ArtAddress([string]$text, [string]$pattern) {
    return [regex]::Replace($text, $pattern, {
        param($match)
        $name = $match.Groups['name'].Value
        if (!$fullArt.Contains($name)) { throw "Bild ohne Eintrag im Art-Manifest: $name" }
        $artInPage[$name] = $fullArt[$name]
        return $match.Groups['head'].Value + $name + '?art=' + $fullArt[$name] + $match.Groups['tail'].Value
    })
}
# The title screen's windmill (inline SVG) must use the same address as the game's
# request for windmill.webp, or the sheet downloads twice.
$html = Set-ArtAddress $html '(?<head>href=")(?<name>[a-z][a-z0-9-]*\.webp)\?art=\d+(?<tail>")'
# Menu backgrounds in the stylesheets (before they are joined and hashed below).
foreach ($css in Get-ChildItem -LiteralPath $stage -File -Filter '*.css') {
    $text = [IO.File]::ReadAllText($css.FullName)
    $changed = Set-ArtAddress $text '(?<head>url\(")(?<name>[a-z][a-z0-9-]*\.webp)(?<tail>"\))'
    if ($changed -ne $text) {
        [IO.File]::WriteAllText($css.FullName, $changed, [Text.UTF8Encoding]::new($false))
        if (Test-Path -LiteralPath "$($css.FullName).br") { Write-Compressed $css.FullName }
    }
}
if ($html -match '\.webp\?art=(?![0-9A-F]{16}")') { throw "index.html enthält noch eine Bildadresse ohne Inhaltshash." }
# One request for all styles instead of 14. The sheets are joined in the order
# of their <link> elements, which keeps the cascade unchanged. A sheet ending
# inside a rule or comment would change meaning when joined, so refuse it.
$sheetLinks = @([regex]::Matches($html, '(?m)^[ \t]*<link rel="stylesheet" href="([a-zA-Z0-9_-]+\.css)">\r?\n'))
if ($sheetLinks.Count -gt 1) {
    $parts = foreach ($link in $sheetLinks) {
        $sheet = $link.Groups[1].Value
        $text = [IO.File]::ReadAllText((Join-Path $stage $sheet)).TrimStart([char]0xFEFF)
        if ($text -match '@(import|charset|namespace)\b') { throw "Stylesheet $sheet nutzt @$($Matches[1]) und kann nicht gebündelt werden." }
        $plain = [regex]::Replace($text, '/\*.*?\*/', '', 'Singleline')
        if ($plain.Contains('/*') -or ($plain.Split('{').Count -ne $plain.Split('}').Count)) {
            throw "Stylesheet $sheet ist nicht abgeschlossen (Klammer oder Kommentar offen)."
        }
        "/* $sheet */`n" + $text.TrimEnd() + "`n"
    }
    $styles = Join-Path $stage 'styles.css'
    [IO.File]::WriteAllText($styles, ($parts -join ''), [Text.UTF8Encoding]::new($false))
    Write-Compressed $styles
    $indent = [regex]::Match($sheetLinks[0].Value, '^[ \t]*').Value
    for ($i = $sheetLinks.Count - 1; $i -ge 0; $i--) {
        $link = $sheetLinks[$i]
        $replacement = if ($i -eq 0) { "$indent<link rel=`"stylesheet`" href=`"styles.css`">`n" } else { '' }
        $html = $html.Remove($link.Index, $link.Length).Insert($link.Index, $replacement)
        foreach ($suffix in '','.br','.gz') {
            $path = (Join-Path $stage $link.Groups[1].Value) + $suffix
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
        }
    }
}
# Keep the layout in sync with the HTML even on hosts that cache CSS for months.
$html = [regex]::Replace($html, 'href="([a-zA-Z0-9_-]+\.css)"', {
    param($match)
    $sheet = $match.Groups[1].Value
    $hash = (Get-FileHash -LiteralPath (Join-Path $stage $sheet) -Algorithm SHA256).Hash.Substring(0, 16)
    return 'href="' + $sheet + '?v=' + $hash + '"'
})
# Inline the classic bootstrap probe so a failed first download is observable.
$probe = [IO.File]::ReadAllText((Join-Path $stage 'diagnostics.js'))
$html = $html.Replace('<script src="diagnostics.js" data-version="dev"></script>', "<script data-version=`"$version`">$probe</script>")
foreach ($suffix in '','.br','.gz') {
    $probePath = Join-Path $stage "diagnostics.js$suffix"
    if (Test-Path -LiteralPath $probePath) { Remove-Item -LiteralPath $probePath }
}
# Static and dynamic imports must resolve to one shared instance of each module.
$imports = [ordered]@{}
foreach ($module in Get-ChildItem -LiteralPath $stage -File -Filter '*.js') {
    if ($module.Name -eq 'sw.js') { continue }
    $hash = (Get-FileHash -LiteralPath $module.FullName -Algorithm SHA256).Hash.Substring(0, 16)
    $imports["./$($module.Name)"] = "./$($module.Name)?v=$hash"
}
$mapping = @{ imports = $imports } | ConvertTo-Json -Compress
$html = $html.Replace('</head>', "    <script type=`"importmap`">$mapping</script>`n</head>")
# The optional encoder runs on the build host only. Advertise variants only
# when present, so a plain SDK build never requests missing mobile files.
if ($encoderPath) {
    $compact = Join-Path $stage 'compact'
    $null = New-Item -ItemType Directory -Path $compact
    $variants = [ordered]@{}
    $menus = 'professions.webp','professions-alternate.webp','player-portraits.webp','menu-icons.webp','menu-emblems.webp'
    foreach ($file in $menus + @('buildings-civic.webp','buildings-frontier.webp','buildings-trades.webp','buildings-tavern.webp','monuments.webp','forest-stone.webp','workers-turn.webp','terrain-materials.webp','main-castle.webp','workers-directions.webp','settlement-markers.webp','watch-hut.webp')) {
        $original = Join-Path $stage $file
        $variant = Join-Path $compact $file
        # Keep cell edges on whole pixels in the five-column portrait grids.
        $size = if ($file -like 'professions*') { '625:625' }
                elseif ($file -eq 'monuments.webp') { '1152:1728' }
                elseif ($file -eq 'buildings-tavern.webp') { '660:220' }
                elseif ($menus -contains $file) { 'iw/2:ih/2' }
                elseif ($file -eq 'workers-turn.webp') { '720:540' }
                elseif ($file -eq 'terrain-materials.webp') { '384:384' }
                elseif ($file -in 'workers-directions.webp','settlement-markers.webp') { '576:576' }
                elseif ($file -eq 'watch-hut.webp') { '701:561' }
                else { '836:836' }
        & $encoderPath -nostdin -loglevel error -i $original -vf "scale=${size}:flags=lanczos" -frames:v 1 -c:v libwebp -quality 85 $variant
        if ($LASTEXITCODE -ne 0) { throw "WebP-Variante fehlgeschlagen: $file" }
        $variants[$file] = (Get-FileHash -LiteralPath $variant -Algorithm SHA256).Hash.Substring(0,16)
    }
}
# Generate alpha bounds after all compact sheets exist. Plain SDK builds
# retain the browser fallback. The production package always ships both sets.
if ($nodePath -and $encoderPath) {
    $crops = Join-Path $artifacts 'art-crops.json'
    & $nodePath (Join-Path $PSScriptRoot 'Wimpeltal.Web/prepare-crops.mjs') $stage $encoderPath $crops
    if ($LASTEXITCODE -ne 0) { throw "Sprite layout generation failed." }
    $layout = [IO.File]::ReadAllText($crops)
    $html = $html.Replace('</head>', "    <script type=`"application/json`" id=`"art-crops`">$layout</script>`n</head>")
} elseif ($withLite) {
    throw "Node.js and FFmpeg are required to generate the mobile release."
}
if ($encoderPath) {
    $smallGoods = Join-Path $compact 'goods.webp'
    if (Test-Path -LiteralPath $smallGoods) {
        $variants['goods.webp'] = (Get-FileHash -LiteralPath $smallGoods -Algorithm SHA256).Hash.Substring(0,16)
    }
    $manifest = $variants | ConvertTo-Json -Compress
    $html = $html.Replace('</head>', "    <script type=`"application/json`" id=`"compact-art`">$manifest</script>`n</head>")
}
# The full-size manifest, after every step that rewrites a sheet (goods.webp).
$fullArt = Get-FullArt
foreach ($name in $artInPage.Keys) {
    if ($fullArt[$name] -ne $artInPage[$name]) { throw "$name wurde nach dem Setzen seiner Adresse in HTML/CSS noch verändert." }
}
$html = $html.Replace('</head>', "    <script type=`"application/json`" id=`"full-art`">$($fullArt | ConvertTo-Json -Compress)</script>`n</head>")
if ($withLite) {
    $liteRoot = Join-Path $stage 'lite'
    $null = New-Item -ItemType Directory -Path $liteRoot
    Copy-Item -LiteralPath (Join-Path $liteBuild 'wwwroot/_framework') -Destination $liteRoot -Recurse
    $html = $html.Replace('</head>', '    <meta name="lite-runtime" content="lite/"></head>')
    if (!$TestPrebuilt) {
        # Inside _framework, so that the hosts' cache rules for hashed files apply.
        Copy-Item -LiteralPath (Join-Path $tabletBuild 'wwwroot/_framework') -Destination (Join-Path $stage '_framework/tablet') -Recurse
        $html = $html.Replace('</head>', '    <meta name="tablet-runtime" content="_framework/tablet/"></head>')
    }
}
[IO.File]::WriteAllText($index, $html, [Text.UTF8Encoding]::new($false))
# Serve one authoritative copy of the entry page, privacy notice and editable
# language configuration. A stale precompressed file can shadow updated text.
foreach ($file in 'index.html','privacy.html','game-config.json') {
    foreach ($extension in 'br','gz') {
        $variant = Join-Path $stage "$file.$extension"
        if (Test-Path -LiteralPath $variant -PathType Leaf) { Remove-Item -LiteralPath $variant }
    }
}
if ($withLite -and !(Test-Path -LiteralPath (Join-Path $stage 'lite/_framework') -PathType Container)) {
    throw "Das Paket verweist auf lite\, aber lite\_framework fehlt."
}

if ($nodePath) {
    & $nodePath (Join-Path $PSScriptRoot 'Wimpeltal.Web/prepare-captions.mjs') $stage
    if ($LASTEXITCODE) { throw "Sprachpakete konnten nicht getrennt werden." }
    foreach ($file in Get-ChildItem -LiteralPath $stage -File -Include 'language.js','locales.js','captions-*.json') {
        Write-Compressed $file.FullName
    }
}

# --- offline.json: the files a device stores for play without network ----------
# offline.js stores them once per version, sw.js answers from that snapshot only
# when the network fails. Left out: the music (large, off by default, played
# through byte ranges), the precompressed copies and the worker itself.
$offline = [ordered]@{ version = $version; common = @(); runtime = @(); lite = @(); tablet = @() }
foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse -Force | Sort-Object FullName) {
    $relative = $file.FullName.Substring($stage.Length + 1).Replace('\','/')
    if ($relative -match '\.(br|gz)$' -or $relative -like 'audio/*' -or $relative -like 'intro/*' -or $relative -in 'advisor.webp','advisor-panel.js' -or $relative -like 'advisor-??.json' -or $relative -in 'sw.js','build.json','offline.json') { continue }
    # A start on the lite runtime still loads blazor.webassembly.js from the full
    # runtime's folder (index.html); it belongs to every snapshot.
    $group = if ($relative -eq '_framework/blazor.webassembly.js') { 'common' } elseif ($relative -like '_framework/tablet/*') { 'tablet' } elseif ($relative -like '_framework/*') { 'runtime' } elseif ($relative -like 'lite/*') { 'lite' } else { 'common' }
    $offline[$group] = @($offline[$group]) + $relative
}
# A start without network reads its version from these two as well.
$offline.common = @($offline.common) + 'build.json' + 'offline.json'
$offlinePath = Join-Path $stage 'offline.json'
[IO.File]::WriteAllText($offlinePath, ($offline | ConvertTo-Json -Depth 3 -Compress), [Text.UTF8Encoding]::new($false))
if (Test-Path -LiteralPath (Join-Path $stage 'wimpeltal.js.br')) { Write-Compressed $offlinePath }

# --- build.json: what this package is, without personal data -------------------
# contentSha256 hashes "relative/path<TAB>sha256<LF>" for every file except
# build.json, sorted by path (ordinal). "harness.py hash <folder>" computes the same.
$hashLines = [Collections.Generic.List[string]]::new()
foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse -Force) {
    $relative = $file.FullName.Substring($stage.Length + 1).Replace('\','/')
    if ($relative -eq 'build.json') { continue }
    $hashLines.Add("$relative`t$((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant())`n")
}
$sortedLines = $hashLines.ToArray()
[Array]::Sort($sortedLines, [StringComparer]::Ordinal)
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $contentHash = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($sortedLines -join '')))) -replace '-', '').ToLowerInvariant()
} finally { $sha.Dispose() }
$runtimes = @(if ($Aot) { 'aot' } else { 'interpreter' })
if ($withLite) { $runtimes += 'lite'; if (!$TestPrebuilt) { $runtimes += 'tablet' } }
$buildInfo = [ordered]@{
    version = $version
    builtUtc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    contentSha256 = $contentHash
    files = $sortedLines.Count
    release = [bool]($Aot -and $missing.Count -eq 0)
    runtimes = $runtimes
    bundledScripts = [bool]$bundlerPath
    bundledStyles = $sheetLinks.Count -gt 1
    compactArt = [bool]$encoderPath
    tools = $tools
    # The test gate (C# suite and web gate set) passed for exactly this content.
    tested = [bool]$runGate
}
if (!$TestPrebuilt) {
    & py -E -X utf8 (Join-Path $PSScriptRoot 'check-strings.py') $stage
    if ($LASTEXITCODE) { throw 'Im Paket fehlen Texte oder sind veraltet.' }
}
[IO.File]::WriteAllText((Join-Path $stage 'build.json'), ($buildInfo | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))

# --- Test gate: the staged package must pass before it replaces anything -------
if ($TestFault -eq 'Gate') { $gateFailed = 'Testgate rot (simuliert).'; throw $gateFailed }
if ($runGate) {
    $steps['package'] = [math]::Round($clock.Elapsed.TotalSeconds)
    if (!$testSide -and !$csharpBefore) { $testSide = Start-Side 'csharp' $testArguments }
    $code = if ($testSide) { Wait-Side $testSide } else { 0 }
    if ($code) {
        $gateFailed = "C#-Tests rot (Exitcode $code, Protokoll: $(Join-Path $artifacts 'csharp.log'))."
        $failure = @{ verdict = 'failed'; csharp = @{ inputs = $csharpInputs; failed = $true } }
        [IO.File]::WriteAllText((Join-Path $stageParent "test-receipt-$version-csharp-failed.json"), ($failure | ConvertTo-Json))
        throw $gateFailed
    }
    # A stopped or red web gate does not cost the C# suite a second time.
    if (!$csharpBefore -and $usePreparation) {
        $green = @{ verdict = 'partial'; csharp = @{ inputs = $csharpInputs; testedWith = $version; passed = $true } }
        [IO.File]::WriteAllText((Join-Path $stageParent "test-receipt-$version-csharp.json"), ($green | ConvertTo-Json))
    }
    if ($usePreparation -and $inputs.source -ne (Get-WebInputs).source) { throw 'Quellen vor der Browserprüfung geändert.' }
    $receipt = Join-Path $artifacts 'web-gate'
    $partialFolder = if ($usePreparation -and !$Prepare) { $stageParent } else { $artifacts }
    $gateWatch = [Diagnostics.Stopwatch]::StartNew()
    & (Join-Path $PSScriptRoot 'Test-Web.ps1') -Package $stage -Set gate -Out $receipt -Jobs $TestJobs -Dotnet $Dotnet -Complete:$AllTests -History $history -ReceiptDirectory $partialFolder -ExpectedPackageHash $contentHash
    $gateExit = $LASTEXITCODE
    $steps['gate'] = [math]::Round($gateWatch.Elapsed.TotalSeconds)
    $record = Get-Content -LiteralPath (Join-Path $receipt 'receipt.json') -Raw | ConvertFrom-Json -AsHashtable -DateKind String
    if (!$record.package.buildJsonMatches -or $record.package.contentSha256 -ne $contentHash -or $record.package.version -ne $version) {
        $gateFailed = 'Testbeleg passt nicht zum gebauten Webpaket.'
        throw $gateFailed
    }
    if ($record.verdict -ne 'passed') { $gateExit = 1 }
    $record.csharp = [ordered]@{ inputs = $csharpInputs; testedWith = if ($csharpBefore) { $csharpBefore } else { $version } }
}
$fileCount = $sortedLines.Count
} # fresh package
if ($usePreparation -and ($inputs.source -ne (Get-WebInputs).source -or $version -ne (Get-ProjectVersion))) {
    throw 'Quellen während des Builds geändert. Paket wird nicht übernommen.'
}
if ($runGate) {
    # A red run keeps its passed tests for the next one, under a name no release uses.
    $partial = Join-Path $stageParent "test-receipt-$version-rot.json"
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    $receiptFile = if ($gateExit) { $partial } else { Join-Path $stageParent "test-receipt-$version.json" }
    [IO.File]::WriteAllText($receiptFile, ($record | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    if ($gateExit) { $gateFailed = "Web-Tests rot (Beleg: $receipt)."; throw $gateFailed }
}

# --- Swap ----------------------------------------------------------------------
Assert-NotLesser 'vor dem Austausch'
if (Test-Path -LiteralPath $destination) {
    $current = Get-Item -LiteralPath $destination
    if (!$current.PSIsContainer -or $current.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw "Das Ausgabeziel muss ein reguläres Verzeichnis sein: $destination"
    }
    Move-Item -LiteralPath $destination -Destination $previous
}
try {
    Move-Item -LiteralPath $stage -Destination $destination
} catch {
    if (Test-Path -LiteralPath $previous) { Move-Item -LiteralPath $previous -Destination $destination }
    throw
}
} catch {
    if (Test-Path -LiteralPath $stage) {
        if ($gateFailed) {
            $review = Join-Path $artifacts 'stage-zur-ansicht'
            try {
                Move-Item -LiteralPath $stage -Destination $review
                Write-Warning "$gateFailed Paket NICHT übernommen. Stage zur Ansicht: $review"
            } catch { Write-Warning "$gateFailed Die Stage konnte nicht verschoben werden und bleibt: $stage" }
        } else {
            try { Remove-Item -LiteralPath $stage -Recurse -Force }
            catch { Write-Warning "Die Stage konnte nicht entfernt werden: $stage" }
        }
    }
    throw
}
# The new package is in place. Removing the previous folder may fail (a file
# open in an editor, a virus scanner); that must not cost the zip.
if (Test-Path -LiteralPath $previous) {
    try {
        $previousPath = (Resolve-Path -LiteralPath $previous).Path
        if ((Split-Path -Parent $previousPath) -ne (Resolve-Path -LiteralPath $stageParent).Path) {
            throw "Das vorherige Paket liegt außerhalb von $stageParent."
        }
        if ($TestFault -eq 'RemovePrevious') { throw "Testfehler beim Entfernen des vorherigen Pakets." }
        # The previous package folder goes; its zip (if any) is never deleted here.
        Remove-Item -LiteralPath $previousPath -Recurse -Force
    } catch {
        Write-Warning "Das vorherige Paket konnte nicht entfernt werden ($($_.Exception.Message)). Bitte später von Hand löschen: $previous"
    }
}

if ($Prepare) {
    $stamp = @{ identity = $identity; version = $version; receipt = (Get-FileHash -LiteralPath $receiptFile).Hash
                metadata = (Get-FileHash -LiteralPath (Join-Path $destination 'build.json')).Hash }
    [IO.File]::WriteAllText((Join-Path $preparation 'ready.json'), ($stamp | ConvertTo-Json))
}
# --- Zip and checksum, written by the script, never by hand --------------------
if ($writeZip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $zipFolder $zipName
    $partial = "$zip.partial"
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    [IO.Compression.ZipFile]::CreateFromDirectory($destination, $partial, [IO.Compression.CompressionLevel]::Optimal, $false)
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }   # only reachable with -Force
    Move-Item -LiteralPath $partial -Destination $zip
    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$zip.sha256", "$zipHash  $zipName`n", [Text.UTF8Encoding]::new($false))
    Write-Output "Paket-Zip: $zip"
    Write-Output "SHA-256:   $zipHash"
}
Write-Output "Dauer:     $([math]::Round($clock.Elapsed.TotalMinutes, 1)) min ($(($steps.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value) s" }) -join ', '))"
Write-Output "Inhalt:    $contentHash ($fileCount Dateien, Version $version)"
Write-Output "Webserver-Verzeichnis: $destination"
} finally {
    # No sibling may still be writing when another build acquires the cache.
    foreach ($child in $children) {
        try {
            if (!$child.HasExited) { $child.Kill($true) }
            $child.WaitForExit()
        } catch { Write-Warning "Build-Prozess: $_" }
        finally { $child.Dispose() }
    }
    if ($cacheLock) { $cacheLock.Dispose() }
    if ($preparationLock) { $preparationLock.Dispose() }
}
