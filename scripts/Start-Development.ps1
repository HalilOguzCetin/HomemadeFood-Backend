param(
    [ValidateRange(1, 65535)][int]$Port = 5062,
    [string]$MediaRoot = $env:HOMEMADEFOOD_MEDIA_WEBROOT,
    [string]$ApiDll
)

$ErrorActionPreference = 'Stop'
$projectDir = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\HomemadeFood.Api'))

if ([string]::IsNullOrWhiteSpace($MediaRoot)) {
    $MediaRoot = Join-Path $env:LOCALAPPDATA 'HomemadeFood\media\wwwroot'
}

$mediaPath = [System.IO.Path]::GetFullPath($MediaRoot)
[System.IO.Directory]::CreateDirectory($mediaPath) | Out-Null

if ([string]::IsNullOrWhiteSpace($ApiDll)) {
    $ApiDll = Join-Path $projectDir 'bin\Debug\net8.0\HomemadeFood.Api.dll'
}

$apiPath = [System.IO.Path]::GetFullPath($ApiDll)
if (-not (Test-Path -LiteralPath $apiPath -PathType Leaf)) {
    throw "Backend DLL bulunamadi. Once dotnet build calistirin: $apiPath"
}

$previousEnvironment = $env:ASPNETCORE_ENVIRONMENT
Push-Location $projectDir
try {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    & dotnet $apiPath --urls "http://localhost:$Port" --webroot $mediaPath
    if ($LASTEXITCODE -ne 0) {
        throw "Backend baslatilamadi (exit code $LASTEXITCODE)."
    }
}
finally {
    Pop-Location
    if ($null -eq $previousEnvironment) {
        Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
    }
    else {
        $env:ASPNETCORE_ENVIRONMENT = $previousEnvironment
    }
}
