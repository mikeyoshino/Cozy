param(
  [ValidateSet('distributed', 'hot-party', 'media')][string]$Scenario = 'distributed',
  [int]$Connections = 10000,
  [int]$WarmupSeconds = 600,
  [int]$DurationSeconds = 3600,
  [int]$MessagesPerSecond = -1,
  [string]$ApiBinaryDirectory = '',
  [string]$WorkerBinaryDirectory = '',
  [switch]$Smoke,
  [switch]$SkipBuild,
  [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$artifacts = 'tests\Cozy.Social.Capacity\bin\product'
if (-not $SkipBuild) {
  foreach ($project in @('tests\Cozy.Social.Capacity.Tests', 'src\server\Cozy.Workers.Media')) {
    $buildArgs = @('build', $project, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts, '--nologo', '-v', 'quiet')
    $output = & $Dotnet @buildArgs 2>&1
    if ($LASTEXITCODE -ne 0 -and ($output -join "`n") -match 'NETSDK1004|NETSDK1064') {
      & $Dotnet restore $project --artifacts-path $artifacts -v quiet
      if ($LASTEXITCODE -ne 0) { throw 'Isolated capacity restore failed.' }
      $output = & $Dotnet @buildArgs 2>&1
    }
    if ($LASTEXITCODE -ne 0) { throw 'Isolated capacity prerequisite build failed.' }
  }
}
$env:COZY_SOCIAL_ISOLATED_TEST = '1'
$env:COZY_SOCIAL_CAPACITY_API_BINARY_DIRECTORY = if ($ApiBinaryDirectory) { $ApiBinaryDirectory } else { "$artifacts\bin\Cozy.Api\release" }
$env:COZY_SOCIAL_CAPACITY_WORKER_BINARY_DIRECTORY = if ($WorkerBinaryDirectory) { $WorkerBinaryDirectory } else { "$artifacts\bin\Cozy.Workers.Media\release" }
$arguments = @(
  "$artifacts\bin\Cozy.Social.Capacity\release\Cozy.Social.Capacity.dll",
  '--broker', '--isolated', '--api', 'https://localhost:53701',
  '--scenario', $Scenario, '--connections', $Connections,
  '--warmup-seconds', $WarmupSeconds, '--duration-seconds', $DurationSeconds,
  '--topology', 'artifacts\social-capacity\broker-topology.json'
)
if ($MessagesPerSecond -ge 0) { $arguments += @('--messages-per-second', $MessagesPerSecond) }
if ($Smoke) { $arguments += '--smoke' }
& $Dotnet @arguments
exit $LASTEXITCODE
