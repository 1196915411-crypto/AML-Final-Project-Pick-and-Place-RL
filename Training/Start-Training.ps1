param(
    [string]$RunId = "panda_pick_place_seed_0",
    [int]$Seed = 0,
    [string]$ConfigPath = "",
    [string]$InitializeFrom = "",
    [string]$PythonPath = "python",
    [string]$TrainerRepo = "",
    [switch]$Resume
)

$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$Python = $PythonPath
$Environment = Join-Path $ProjectRoot "Builds\PandaPickPlace\PandaPickPlace.exe"
$Config = if ([string]::IsNullOrWhiteSpace($ConfigPath)) {
    Join-Path $PSScriptRoot "panda_pick_place_ppo.yaml"
} else {
    $ConfigPath
}
$Results = Join-Path $ProjectRoot "Results\runs"
$Temp = Join-Path $ProjectRoot "Tools\temp"

if (-not (Get-Command $Python -ErrorAction SilentlyContinue)) {
    throw "Python was not found. Pass -PythonPath with a Python 3.10 executable containing ML-Agents."
}
if (-not (Test-Path $Environment)) {
    throw "Training executable was not found. In Unity select: RL Pick Place > Build Windows Training Environment"
}

New-Item -ItemType Directory -Force -Path $Results,$Temp | Out-Null
$env:TEMP = $Temp
$env:TMP = $Temp
if (-not [string]::IsNullOrWhiteSpace($TrainerRepo)) {
    $env:PYTHONPATH = "$(Join-Path $TrainerRepo 'ml-agents');$(Join-Path $TrainerRepo 'ml-agents-envs')"
}
$env:CUDA_VISIBLE_DEVICES = "-1"

$Arguments = @(
    "-m", "mlagents.trainers.learn",
    $Config,
    "--env", $Environment,
    "--run-id", $RunId,
    "--seed", $Seed,
    "--results-dir", $Results,
    "--num-envs", "1",
    "--no-graphics",
    "--torch-device", "cpu"
)
if ($Resume) { $Arguments += "--resume" }
if (-not [string]::IsNullOrWhiteSpace($InitializeFrom)) {
    $Arguments += @("--initialize-from", $InitializeFrom)
}

Write-Host "Starting ML-Agents PPO training: $RunId (seed $Seed)"
& $Python @Arguments
exit $LASTEXITCODE
