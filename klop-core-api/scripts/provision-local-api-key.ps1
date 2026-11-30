param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('KLOP_PLATFORM_APP', 'KLOP_CORE_ADMIN')]
    [string] $AccountCode,
    [string] $RuntimeDatabasePath,
    [ValidateRange(1, 365)]
    [int] $ExpiryDays = 90
)

$ErrorActionPreference = 'Stop'
$projectRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$toolProject = Join-Path (Join-Path $PSScriptRoot 'KLOP.Core.DatabaseStudio') 'KLOP.Core.DatabaseStudio.csproj'
$arguments = @(
    'run',
    '--project',
    $toolProject,
    '--',
    'provision-key',
    $projectRoot,
    $AccountCode
)
if ($RuntimeDatabasePath) {
    $arguments += (Resolve-Path $RuntimeDatabasePath)
} else {
    $apiRuntimeDirectory = Join-Path (Join-Path $projectRoot 'src\KLOP.Core.Api') 'App_Data'
    $arguments += (Join-Path $apiRuntimeDirectory 'KlopCoreDB.db')
}
$arguments += $ExpiryDays.ToString()
dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
