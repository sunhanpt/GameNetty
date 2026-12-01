[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [string] $BuildDirectory,
    [string] $CosRoot,
    [string] $CosCliPath,
    [string] $CosConfigPath,
    [string] $LogPath,
    [switch] $EmitProgressEvents
)

$ErrorActionPreference = 'Stop'
$sourceDirectory = (Resolve-Path -LiteralPath $BuildDirectory).Path
if ([string]::IsNullOrWhiteSpace($CosRoot)) {
    $deliveryPath = Join-Path $PSScriptRoot 'Unity/Assets/Resources/GameAssetDelivery.json'
    $delivery = Get-Content -LiteralPath $deliveryPath -Raw | ConvertFrom-Json
    $platform = Split-Path -Leaf (Split-Path -Parent (Split-Path -Parent $sourceDirectory))
    if ($platform -ceq 'MiniGame') {
        throw 'MiniGame output does not identify its subplatform. Pass -CosRoot for the intended subplatform, or publish through the Tuanjie editor menu.'
    }
    if ($platform -ceq 'WeixinMiniGame' -and $delivery.weixinCosRoot) {
        $CosRoot = $delivery.weixinCosRoot
    } else {
        $CosRoot = $delivery.cosRoot
    }
}

$destination = $null
if (-not [uri]::TryCreate($CosRoot, [UriKind]::Absolute, [ref] $destination) -or
    $destination.Scheme -ne 'https' -or -not $destination.IsDefaultPort -or
    $destination.UserInfo -or $destination.Query -or $destination.Fragment -or
    $destination.Host -notmatch '^(?<bucket>[a-z0-9][a-z0-9-]*-[0-9]+)\.(?<endpoint>cos\.[a-z0-9-]+\.myqcloud\.com)$') {
    throw 'CosRoot must be the HTTPS URL of a COS bucket default origin and resource prefix.'
}
$bucket = $Matches.bucket
$endpoint = $Matches.endpoint
$prefix = $destination.AbsolutePath.Trim('/')
if ($prefix -notmatch '^[A-Za-z0-9._-]+(?:/[A-Za-z0-9._-]+)*$') {
    throw 'Use a dedicated COS resource prefix with letters, numbers, dots, underscores, and hyphens.'
}
$objectRoot = "cos://$bucket/$prefix"
$publicRoot = $destination.AbsoluteUri.TrimEnd('/')

$versionFile = Get-Item -LiteralPath (Join-Path $sourceDirectory 'GameNetty.version')
$version = (Get-Content -LiteralPath $versionFile.FullName -Raw).Trim()
if ($version -cnotmatch '\A[a-zA-Z0-9][a-zA-Z0-9._-]*\z') {
    throw 'Invalid GameNetty package version.'
}
$manifestName = "GameNetty_$version"
$manifestFile = Get-Item -LiteralPath (Join-Path $sourceDirectory "$manifestName.bytes")
$hashFile = Get-Item -LiteralPath (Join-Path $sourceDirectory "$manifestName.hash")
$reportPath = Join-Path $sourceDirectory "$manifestName.report"
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
if ($report.Summary.BuildPackageName -cne 'GameNetty' -or
    $report.Summary.BuildPackageVersion -cne $version -or
    @($report.BundleInfos).Count -eq 0 -or
    $report.Summary.AllBundleTotalCount -ne @($report.BundleInfos).Count -or
    $manifestFile.Length -eq 0 -or $hashFile.Length -eq 0) {
    throw 'Incomplete or mismatched YooAsset build output.'
}

$bundles = foreach ($entry in $report.BundleInfos) {
    if ($entry.FileName -cnotmatch '\A[a-f0-9]{32}\.bundle\z') {
        throw "Expected a hash-named AssetBundle in the build report: $($entry.FileName)"
    }
    $file = Get-Item -LiteralPath (Join-Path $sourceDirectory $entry.FileName)
    if ($file.PSIsContainer -or $file.Length -ne $entry.FileSize -or
        (Get-FileHash -LiteralPath $file.FullName -Algorithm MD5).Hash -ne $file.BaseName) {
        throw "AssetBundle does not match the hash-named build output: $($entry.FileName)"
    }
    $file
}

if (-not $PSCmdlet.ShouldProcess($publicRoot, "Publish GameNetty $version ($(@($bundles).Count) bundles)")) {
    return
}

if ([string]::IsNullOrWhiteSpace($LogPath)) {
    $stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfff')
    $LogPath = Join-Path $PSScriptRoot "Logs/asset-release/cos-$version-$stamp-$PID.log"
}
$LogPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LogPath)
$logDirectory = [IO.Path]::GetDirectoryName($LogPath)
$nativeLogDirectory = Join-Path $logDirectory ([IO.Path]::GetFileNameWithoutExtension($LogPath) + '-coscli')
$logWriter = $null
$upload = [pscustomobject] @{
    TotalFiles = @($bundles).Count + 3
    TotalBytes = [long] (($bundles | Measure-Object -Property Length -Sum).Sum) +
        $manifestFile.Length + $hashFile.Length + $versionFile.Length
    CompletedFiles = 0
    CompletedBytes = [long] 0
}

function Write-PublishLog {
    param([string] $Message)

    $ErrorActionPreference = 'Stop'
    $line = '{0:yyyy-MM-dd HH:mm:ss.fff zzz} {1}' -f [DateTimeOffset]::Now, $Message
    if ($EmitProgressEvents) {
        [Console]::WriteLine($line)
    } else {
        $logWriter.WriteLine($line)
    }
}

function Report-PublishProgress {
    param([string] $Step, [switch] $Verified)

    $percent = if ($Verified) { 100 } else {
        [int] [Math]::Min(99, [Math]::Floor(100.0 * $upload.CompletedBytes / $upload.TotalBytes))
    }
    $detail = '{0} | {1}/{2} files | {3:N2}/{4:N2} MiB' -f $Step,
        $upload.CompletedFiles, $upload.TotalFiles, ($upload.CompletedBytes / 1MB), ($upload.TotalBytes / 1MB)
    Write-PublishLog "[$percent%] $detail"
    if ($EmitProgressEvents) {
        $eventLine = @{ percent = $percent; detail = $detail } | ConvertTo-Json -Compress
        [Console]::WriteLine("GAMENETTY_COS_PROGRESS $eventLine")
    } else {
        Write-Progress -Id 1 -Activity "Publish GameNetty $version to COS" -Status $detail -PercentComplete $percent
    }
}

function Send-CosObject {
    param([System.IO.FileInfo] $File, [string] $CacheControl)

    Report-PublishProgress "Uploading $($File.Name)"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    # Windows PowerShell wraps native stderr as ErrorRecord, including normal CLI output.
    $ErrorActionPreference = 'Continue'
    $PSNativeCommandUseErrorActionPreference = $false
    $global:LASTEXITCODE = $null
    & $cli.Source cp $File.FullName "$objectRoot/$($File.Name)" @options --meta "Cache-Control:$CacheControl" 2>&1 |
        ForEach-Object { Write-PublishLog "COSCLI $_" }
    $exitCode = $global:LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($null -eq $exitCode) {
        throw "COS upload failed for $($File.Name). COSCLI did not return an exit code."
    }
    if ($exitCode -ne 0) {
        throw "COS upload failed for $($File.Name) (exit $exitCode)."
    }
    $upload.CompletedFiles++
    $upload.CompletedBytes += $File.Length
    Report-PublishProgress ("Uploaded {0} ({1:N1} s)" -f $File.Name, $timer.Elapsed.TotalSeconds)
}

try {
    [IO.Directory]::CreateDirectory($nativeLogDirectory) | Out-Null
    if (-not $EmitProgressEvents) {
        $logWriter = [IO.StreamWriter]::new($LogPath, $true, [Text.UTF8Encoding]::new($false))
        $logWriter.AutoFlush = $true
        Write-Host "Upload log: $LogPath"
    }
    Write-PublishLog "Publishing GameNetty $version from $sourceDirectory to $publicRoot"
    Write-PublishLog "COSCLI diagnostic logs: $nativeLogDirectory"
    Report-PublishProgress 'Preparing upload'

    if ([string]::IsNullOrWhiteSpace($CosCliPath)) {
        $localCli = Join-Path $PSScriptRoot 'Logs/cos-tools/coscli.exe'
        $CosCliPath = if (Test-Path -LiteralPath $localCli -PathType Leaf) { $localCli } else { 'coscli' }
    }
    $cli = Get-Command $CosCliPath -CommandType Application -ErrorAction Stop
    $options = @('--init-skip', '--endpoint', $endpoint,
        '--process-log-path', $nativeLogDirectory, '--fail-output-path', $nativeLogDirectory)
    if ($CosConfigPath) {
        $options += @('--config-path', (Resolve-Path -LiteralPath $CosConfigPath).Path)
    }

    foreach ($bundle in $bundles) {
        Send-CosObject $bundle 'public,max-age=31536000,immutable'
    }
    Send-CosObject $manifestFile 'no-cache'
    Send-CosObject $hashFile 'no-cache'

    foreach ($file in @($manifestFile, $hashFile, @($bundles)[0])) {
        $url = "$publicRoot/$($file.Name)"
        Report-PublishProgress "Checking public access for $($file.Name)"
        try {
            $response = Invoke-WebRequest -Uri $url -Method Head -TimeoutSec 30 -MaximumRedirection 0 -UseBasicParsing
            if ([long] @($response.Headers['Content-Length'])[0] -ne $file.Length) {
                throw 'COS returned a different object length.'
            }
            Write-PublishLog "Verified public access to $url"
        } catch {
            throw "Anonymous COS read failed for $url. GameNetty.version has not been updated. $($_.Exception.Message)"
        }
    }

    Send-CosObject $versionFile 'no-cache,no-store,max-age=0'
    $versionUrl = "$publicRoot/GameNetty.version"
    Report-PublishProgress 'Verifying the published version'
    try {
        $probe = "$($versionUrl)?t=$([DateTime]::UtcNow.Ticks)"
        $published = (Invoke-WebRequest -Uri $probe -TimeoutSec 30 -MaximumRedirection 0 -UseBasicParsing).Content
        if ($published -is [byte[]]) {
            $published = [Text.Encoding]::UTF8.GetString($published)
        }
        if ($published.Trim() -cne $version) {
            throw "Remote version does not match $version."
        }
    } catch {
        throw "Version object was uploaded, but anonymous verification failed at $versionUrl. $($_.Exception.Message)"
    }

    Report-PublishProgress 'Publish verified' -Verified
    Write-PublishLog "Published GameNetty $version at $versionUrl"
    Write-Output "Published GameNetty $version at $versionUrl"
} catch {
    if ($EmitProgressEvents -or $null -ne $logWriter) {
        Write-PublishLog "FAILED $($_.Exception.Message)"
    }
    throw
} finally {
    if ($null -ne $logWriter) {
        Write-Progress -Id 1 -Activity "Publish GameNetty $version to COS" -Completed
        $logWriter.Dispose()
    }
}
