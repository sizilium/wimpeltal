#Requires -Version 7
# Start once after the last editing pass. The worker runs in its own process.
param(
    [string]$Dotnet = $(if ($env:WIMPELTAL_DOTNET) { $env:WIMPELTAL_DOTNET } else { 'dotnet' }),
    [string]$Esbuild = $(if ($env:WIMPELTAL_ESBUILD) { $env:WIMPELTAL_ESBUILD } else { 'esbuild' }),
    [ValidateRange(0,8)][int]$TestJobs = 0,
    [switch]$Wait,
    [Parameter(DontShow)][ValidatePattern('^prepare-[0-9-]+$')][string]$WorkerLog
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'web-cache.ps1')
$folder = Get-WebPreparationRoot
[IO.Directory]::CreateDirectory($folder) | Out-Null
# The child owns both log files, so logging survives the launching shell.
if ($WorkerLog) {
    $log = Join-Path $folder $WorkerLog
    $env:DOTNET_ROOT = Split-Path -Parent $Dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
    try {
        & (Join-Path $PSScriptRoot 'Publish-Web.ps1') -Prepare -Dotnet $Dotnet -Esbuild $Esbuild -TestJobs $TestJobs > "$log.log" 2> "$log.err"
    } catch {
        $_ | Out-File -LiteralPath "$log.err" -Append -Encoding utf8
        throw
    }
    return
}
$name = "prepare-$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')-$PID"
$log = Join-Path $folder $name
$exe = (Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
if (!$exe -or $Esbuild.Contains('"')) { throw 'Ungültiger Werkzeugpfad.' }
$arguments = @('-NoProfile', '-NonInteractive', '-File', ('"' + $PSCommandPath + '"'),
    '-WorkerLog', $name, '-Dotnet', ('"' + $exe + '"'), '-Esbuild', ('"' + $Esbuild.TrimEnd('\') + '"'), '-TestJobs', $TestJobs)
$worker = Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -WindowStyle Hidden -PassThru -WorkingDirectory $PSScriptRoot -ArgumentList $arguments
Write-Host "Webvorbereitung PID $($worker.Id)   $log.log   $log.err"
if ($Wait) {
    $worker.WaitForExit()
    if ($worker.ExitCode) { throw "Webvorbereitung fehlgeschlagen. Siehe $log.err" }
}
