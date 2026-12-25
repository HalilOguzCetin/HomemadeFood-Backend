param(
    [Parameter(Mandatory = $true)][string]$SourceWebRoot,
    [string]$MediaRoot = $env:HOMEMADEFOOD_MEDIA_WEBROOT
)

$ErrorActionPreference = 'Stop'
$sourcePath = (Resolve-Path -LiteralPath $SourceWebRoot).Path
if ([string]::IsNullOrWhiteSpace($MediaRoot)) {
    $MediaRoot = Join-Path $env:LOCALAPPDATA 'HomemadeFood\media\wwwroot'
}
$targetPath = [System.IO.Path]::GetFullPath($MediaRoot)

if ($sourcePath.TrimEnd([char[]]@('\', '/')) -eq
    $targetPath.TrimEnd([char[]]@('\', '/'))) {
    throw 'Kaynak ve hedef medya dizini ayni olamaz.'
}

$items = @(
    foreach ($kind in @('foods', 'producers')) {
        $sourceDir = Join-Path $sourcePath "uploads\$kind"
        if (-not (Test-Path -LiteralPath $sourceDir -PathType Container)) { continue }
        foreach ($file in (Get-ChildItem -LiteralPath $sourceDir -File)) {
            [PSCustomObject]@{
                Source = $file.FullName
                Destination = Join-Path $targetPath "uploads\$kind\$($file.Name)"
            }
        }
    }
)

# Check every existing destination before copying anything.
foreach ($item in $items) {
    if (Test-Path -LiteralPath $item.Destination) {
        $sourceHash = (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash
        $targetHash = (Get-FileHash -LiteralPath $item.Destination -Algorithm SHA256).Hash
        if ($sourceHash -ne $targetHash) {
            throw "Hedefte farkli icerikli medya dosyasi var: $($item.Destination)"
        }
    }
}

$copied = 0
foreach ($item in $items) {
    if (-not (Test-Path -LiteralPath $item.Destination)) {
        [System.IO.Directory]::CreateDirectory((Split-Path -Parent $item.Destination)) | Out-Null
        Copy-Item -LiteralPath $item.Source -Destination $item.Destination
        $copied++
    }
    if ((Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $item.Destination -Algorithm SHA256).Hash) {
        throw "Kopyalanan medya dosyasi dogrulanamadi: $($item.Destination)"
    }
}

Write-Output "Dogrulanan dosya: $($items.Count); yeni kopya: $copied; hedef: $targetPath"
