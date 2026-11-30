$ErrorActionPreference = 'Stop'
$projectRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$toolProject = Join-Path (Join-Path $PSScriptRoot 'KLOP.Core.DatabaseStudio') 'KLOP.Core.DatabaseStudio.csproj'
dotnet run --project $toolProject -- validate $projectRoot
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
