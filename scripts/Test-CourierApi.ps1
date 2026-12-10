param(
    [string]$SecretFile
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoRoot 'HomemadeFood.Api.IntegrationTests/HomemadeFood.Api.IntegrationTests.csproj'
$oldConnection = $env:TEST_MYSQL_CONNECTION
try {
    if (-not $env:TEST_MYSQL_CONNECTION) {
        if (-not $SecretFile) {
            [xml]$apiProject = Get-Content (Join-Path $repoRoot 'HomemadeFood.Api/HomemadeFood.Api.csproj') -Raw
            $secretId = [string]$apiProject.Project.PropertyGroup.UserSecretsId
            $SecretFile = Join-Path ([Environment]::GetFolderPath('ApplicationData')) "Microsoft/UserSecrets/$secretId/secrets.json"
        }
        $secrets = Get-Content -LiteralPath $SecretFile -Raw | ConvertFrom-Json
        $env:TEST_MYSQL_CONNECTION = $secrets.'ConnectionStrings:DefaultConnection'
        if (-not $env:TEST_MYSQL_CONNECTION) { $env:TEST_MYSQL_CONNECTION = $secrets.ConnectionStrings.DefaultConnection }
        if (-not $env:TEST_MYSQL_CONNECTION) { throw 'A MySQL connection is required in User Secrets or TEST_MYSQL_CONNECTION.' }
        $secrets = $null
    }
    # Separate build configuration avoids the executable used by Visual Studio.
    dotnet build $project --configuration CourierSchema
    if ($LASTEXITCODE -ne 0) { throw 'Integration test build failed.' }
    $runner = Join-Path $repoRoot 'HomemadeFood.Api.IntegrationTests/bin/CourierSchema/net8.0/HomemadeFood.Api.IntegrationTests.dll'
    $api = Join-Path $repoRoot 'HomemadeFood.Api/bin/CourierSchema/net8.0/HomemadeFood.Api.dll'
    dotnet $runner --api-dll $api
    if ($LASTEXITCODE -ne 0) { throw 'Courier API integration tests failed.' }
} finally {
    if ($null -eq $oldConnection) { Remove-Item Env:TEST_MYSQL_CONNECTION -ErrorAction SilentlyContinue }
    else { $env:TEST_MYSQL_CONNECTION = $oldConnection }
}
