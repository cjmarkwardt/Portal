# Installs the Dev runner: install.ps1 <address of Dev> <pairing code>
param([Parameter(Mandatory)][string]$Url, [Parameter(Mandatory)][string]$Code)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/')
$runner = if ($env:DEV_RUNNER_HOME) { $env:DEV_RUNNER_HOME } else { Join-Path $env:LOCALAPPDATA 'dev-runner' }
New-Item -ItemType Directory -Force $runner | Out-Null

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet -or -not (& $dotnet --list-sdks | Select-String '^10\.')) {
    $script = Join-Path $runner 'dotnet-install.ps1'
    Invoke-WebRequest -UseBasicParsing https://dot.net/v1/dotnet-install.ps1 -OutFile $script
    & $script -Channel 10.0 -InstallDir (Join-Path $runner 'dotnet')
    $dotnet = Join-Path $runner 'dotnet\dotnet.exe'
}

$package = Join-Path $runner 'package.zip'
Invoke-WebRequest -UseBasicParsing "$Url/runner/windows" -OutFile $package
$app = Join-Path $runner 'app\install'
if (Test-Path $app) { Remove-Item -Recurse -Force $app }
Expand-Archive $package $app
Remove-Item $package

& $dotnet (Join-Path $app 'dev-runner.dll') install $Url $Code
