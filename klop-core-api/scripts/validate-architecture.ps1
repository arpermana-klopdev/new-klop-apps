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
$forbiddenMappings = '\bMap(Get|Post|Put|Delete|Group|Path)\s*\('
$matches = Get-ChildItem $apiSourceRoot -Recurse -Filter '*.cs' |
    Select-String -Pattern $forbiddenMappings
if ($matches) {
    $matches | ForEach-Object { Write-Error "$($_.Path):$($_.LineNumber): $($_.Line.Trim())" }
    throw 'Minimal API route mapping is not permitted.'
}

$programFile = Join-Path $apiSourceRoot 'Program.cs'
$programSource = Get-Content -Raw $programFile
if (($programSource -notmatch '\bAddControllers\s*\(') -or ($programSource -notmatch '\bMapControllers\s*\(')) {
    throw 'The API must register MVC controllers and map controller routes.'
}

$controllerFiles = @(Get-ChildItem (Join-Path $apiSourceRoot 'Controllers') -Filter '*.cs')
if ($controllerFiles.Count -eq 0) {
    throw 'At least one controller with attribute routing is required.'
}
foreach ($controllerFile in $controllerFiles) {
    $controllerSource = Get-Content -Raw $controllerFile.FullName
    if ($controllerSource -match '\babstract\s+class\s+\w+') {
        continue
    }

    if (($controllerSource -notmatch '\[ApiController\]') -or ($controllerSource -notmatch '\[Route\s*\(')) {
        throw "$($controllerFile.FullName) must use ApiController and attribute routing."
    }
}

Write-Output 'Architecture dependency and controller-only route checks passed.'
