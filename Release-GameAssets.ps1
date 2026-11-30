[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidatePattern('\A[a-zA-Z0-9][a-zA-Z0-9._-]*\z')]
    [string] $Version = [DateTime]::UtcNow.ToString('yyyyMMddHHmmssfff', [Globalization.CultureInfo]::InvariantCulture),
    [string] $TuanjiePath,
    [string] $CosCliPath,
    [string] $CosConfigPath,
    [switch] $BuildOnly,
    [ValidateRange(10, 7200)]
    [int] $BuildTimeoutSeconds = 1800
)

$ErrorActionPreference = 'Stop'
$Platform = 'WeixinMiniGame'
$BuildTarget = 'MiniGame'
$project = Join-Path $PSScriptRoot 'Unity'
$outputDirectory = Join-Path $project "Bundles/$BuildTarget/GameNetty/$Version"
$deliveryFile = Join-Path $project 'Assets/Resources/GameAssetDelivery.json'
$cosRoot = (Get-Content -LiteralPath $deliveryFile -Raw | ConvertFrom-Json).weixinCosRoot
if (-not $BuildOnly -and [string]::IsNullOrWhiteSpace($cosRoot)) {
    throw "Missing weixinCosRoot in $deliveryFile."
}
if (Test-Path -LiteralPath $outputDirectory) {
    throw "Build version already exists: $outputDirectory. Use Publish-GameAssetsToCos.ps1 to retry an existing build."
}

$target = if ($BuildOnly) { $outputDirectory } else { $cosRoot }
$operation = if ($BuildOnly) { "Build GameNetty $Platform $Version" } else { "Build and publish GameNetty $Platform $Version" }
if (-not $PSCmdlet.ShouldProcess($target, $operation)) {
    return
}

$editorLock = Join-Path $project 'Temp/TuanjieLockfile'
if (Test-Path -LiteralPath $editorLock -PathType Leaf) {
    try {
        $lockProbe = [IO.File]::Open($editorLock, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lockProbe.Dispose()
    } catch {
        $errorCode = $_.Exception.GetBaseException().HResult -band 0xFFFF
        if ($errorCode -in 32, 33) {
            throw 'Tuanjie has this project open. Save and close the project for batch release, or build with GameNetty > YooAsset > Build Content in the open editor.'
        }
        throw
    }
}

if ([string]::IsNullOrWhiteSpace($TuanjiePath)) {
    $projectVersionFile = Join-Path $project 'ProjectSettings/ProjectVersion.txt'
    $projectVersion = Select-String -LiteralPath $projectVersionFile -Pattern '^m_EditorVersion:\s*(\S+)' | Select-Object -First 1
    if (-not $projectVersion) {
        throw "Unable to determine the Tuanjie editor version from $projectVersionFile."
    }
    $editorVersion = $projectVersion.Matches[0].Groups[1].Value
    $TuanjiePath = Join-Path $env:ProgramFiles "Tuanjie/Hub/Editor/$editorVersion/Editor/Tuanjie.exe"
}
$editor = (Get-Item -LiteralPath $TuanjiePath).FullName
$logs = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'Logs/asset-release') -Force).FullName
$buildLog = Join-Path $logs "$Platform-$Version.log"
$arguments = @(
    '-batchmode', '-nographics', '-quit',
    '-projectPath', ('"{0}"' -f $project),
    '-buildTarget', $BuildTarget, '-minigamesubplatform', 'weixin',
    '-executeMethod', 'GameNetty.Editor.GameNettyAssetBuild.Build',
    '-logFile', ('"{0}"' -f $buildLog)
)

$previousVersion = $env:GAMENETTY_ASSET_VERSION
$previousTarget = $env:GAMENETTY_EXPECTED_ASSET_TARGET
try {
    $env:GAMENETTY_ASSET_VERSION = $Version
    $env:GAMENETTY_EXPECTED_ASSET_TARGET = $Platform
    Write-Output "Building GameNetty $Platform $Version. Log: $buildLog"
    $process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit($BuildTimeoutSeconds * 1000)) {
        if (-not $process.HasExited) {
            $process.Kill()
        }
        throw "Tuanjie build timed out. Check $buildLog and whether the project is already open in the editor."
    }
    if ($process.ExitCode -ne 0) {
        throw "Tuanjie build failed (exit $($process.ExitCode)). Check $buildLog."
    }
} finally {
    $env:GAMENETTY_ASSET_VERSION = $previousVersion
    $env:GAMENETTY_EXPECTED_ASSET_TARGET = $previousTarget
}

$versionFile = Join-Path $outputDirectory 'GameNetty.version'
if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf) -or
    (Get-Content -LiteralPath $versionFile -Raw).Trim() -cne $Version) {
    throw "No matching GameNetty build was produced at $outputDirectory. Check $buildLog."
}
Write-Output "Built GameNetty $Version at $outputDirectory"

if (-not $BuildOnly) {
    $publisher = Join-Path $PSScriptRoot 'Publish-GameAssetsToCos.ps1'
    & $publisher -BuildDirectory $outputDirectory -CosRoot $cosRoot -CosCliPath $CosCliPath -CosConfigPath $CosConfigPath
}
