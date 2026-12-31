# Local cache only. A prepared build never touches the upload folder.
function Get-WebPreparationRoot {
    $id = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($PSScriptRoot))).Substring(0,16)
    Join-Path $env:LOCALAPPDATA "Wimpeltal-Build/prepared-$id"
}

function Get-WebInputs {
    $data = & py -E -X utf8 (Join-Path $PSScriptRoot 'web-inputs.py')
    if ($LASTEXITCODE -or !$data) { throw "Quellstand konnte nicht geprüft werden." }
    $data | ConvertFrom-Json
}

function Get-PreparedWeb([string]$folder, [string]$identity, [string]$version) {
    $stamp = Join-Path $folder 'ready.json'
    if (!(Test-Path -LiteralPath $stamp)) { return }
    try {
        $ready = Get-Content -LiteralPath $stamp -Raw | ConvertFrom-Json
        if ($ready.identity -cne $identity -or $ready.version -ne $version) { return }
        $file = Join-Path $folder "test-receipt-$version.json"
        if ((Get-FileHash -LiteralPath $file).Hash -ne $ready.receipt) { return }
        $record = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable -DateKind String
        if ($record.verdict -ne 'passed' -or !$record.package.buildJsonMatches -or
            $record.package.version -ne $version -or !$record.csharp.inputs -or !$record.results.Count -or
            @($record.results | Where-Object { $_.result -notin 'passed','unchanged' }).Count) { return }
        $metadata = Join-Path $folder 'web/build.json'
        if ((Get-FileHash -LiteralPath $metadata).Hash -ne $ready.metadata) { return }
        $info = Get-Content -LiteralPath $metadata -Raw | ConvertFrom-Json
        if (!$info.tested -or !$info.release -or $info.version -ne $version -or
            $info.contentSha256 -ne $record.package.contentSha256) { return }
        $hash = & py -E -X utf8 (Join-Path $PSScriptRoot 'Wimpeltal.Test/Web/harness.py') hash (Join-Path $folder 'web')
        if (!$LASTEXITCODE -and $hash -eq $info.contentSha256) { return $record }
    } catch { Write-Warning "Vorbereitung unvollständig. Erstelle Paket neu. $_" }
}

# The SDK still builds on every cache miss. Archive only clean SDK output, never
# hand-assemble a runtime from current source and an older collection of files.
function Restore-WebOutput([string]$store, [string]$name, [string]$fingerprint, [string]$folder) {
    $path = Join-Path $store "$name.zip"
    if (!(Test-Path -LiteralPath "$path.json")) { return $false }
    try {
        $saved = Get-Content -LiteralPath "$path.json" -Raw | ConvertFrom-Json
        if ($saved.key -ne $fingerprint -or (Get-FileHash -LiteralPath $path).Hash -ne $saved.hash) { return $false }
        [IO.Compression.ZipFile]::ExtractToDirectory($path, $folder)
        Write-Host "SDK-Ausgabe unverändert: $name"
        return $true
    } catch {
        if (Test-Path -LiteralPath $folder) { throw } # Never publish a partly extracted runtime.
        Write-Warning "SDK-Cache verworfen: $_"
        return $false
    }
}

function Save-WebOutput([string]$store, [string]$name, [string]$fingerprint, [string]$folder) {
    $path = Join-Path $store "$name.zip"
    try {
        [IO.Directory]::CreateDirectory($store) | Out-Null
        $temp = "$path.$([guid]::NewGuid().ToString('N')).tmp"
        [IO.Compression.ZipFile]::CreateFromDirectory($folder, $temp, [IO.Compression.CompressionLevel]::NoCompression, $false)
        $entry = @{ key = $fingerprint; hash = (Get-FileHash -LiteralPath $temp).Hash }
        [IO.File]::Move($temp, $path, $true)
        [IO.File]::WriteAllText("$path.json", ($entry | ConvertTo-Json))
    } catch { Write-Warning "SDK-Cache nicht geschrieben: $_" }
}
