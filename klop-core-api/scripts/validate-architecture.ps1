$ErrorActionPreference = 'Stop'
$projectRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$sourceRoot = Join-Path $projectRoot 'src'

$allowedReferences = @{
    'KLOP.Core.Domain' = @()
    'KLOP.Core.Contracts' = @()
    'KLOP.Core.Application' = @('KLOP.Core.Domain', 'KLOP.Core.Contracts')
    'KLOP.Core.Infrastructure' = @('KLOP.Core.Application')
    'KLOP.Core.Api' = @('KLOP.Core.Application', 'KLOP.Core.Contracts', 'KLOP.Core.Infrastructure')
    'KLOP.Core.Worker' = @('KLOP.Core.Application')
}

foreach ($projectName in $allowedReferences.Keys) {
    $projectFile = Join-Path $sourceRoot "$projectName\$projectName.csproj"
    [xml]$project = Get-Content -Raw $projectFile
    $references = @($project.SelectNodes('//ProjectReference') | ForEach-Object {
        $referencePath = $_.GetAttribute('Include').Replace('\', '/')
        [IO.Path]::GetFileNameWithoutExtension($referencePath)
    })
    foreach ($reference in $references) {
        if ($reference -notin $allowedReferences[$projectName]) {
            throw "$projectName has forbidden project reference $reference."
        }
    }
}

$apiSourceRoot = Join-Path $sourceRoot 'KLOP.Core.Api'
$forbiddenMappings = '\bMap(Get|Post|Put|Delete|Group)\s*\('
$matches = Get-ChildItem $apiSourceRoot -Recurse -Filter '*.cs' |
    Select-String -Pattern $forbiddenMappings
if ($matches) {
    $matches | ForEach-Object { Write-Error "$($_.Path):$($_.LineNumber): $($_.Line.Trim())" }
    throw 'Minimal API route mapping is not permitted.'
}

Write-Output 'Architecture dependency and controller-only route checks passed.'
