[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [string] $BuildDirectory,
    [string] $CosRoot,
    [string] $CosCliPath,
    [string] $CosConfigPath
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

if ([string]::IsNullOrWhiteSpace($CosCliPath)) {
    $localCli = Join-Path $PSScriptRoot 'Logs/cos-tools/coscli.exe'
    $CosCliPath = if (Test-Path -LiteralPath $localCli -PathType Leaf) { $localCli } else { 'coscli' }
}
$cli = Get-Command $CosCliPath -CommandType Application -ErrorAction Stop
$options = @('--init-skip', '--endpoint', $endpoint)
if ($CosConfigPath) {
    $options += @('--config-path', (Resolve-Path -LiteralPath $CosConfigPath).Path)
}

function Send-CosObject {
    param([System.IO.FileInfo] $File, [string] $CacheControl)

    & $cli.Source cp $File.FullName "$objectRoot/$($File.Name)" @options --meta "Cache-Control:$CacheControl"
    if ($LASTEXITCODE -ne 0) {
        throw "COS upload failed for $($File.Name) (exit $LASTEXITCODE)."
    }
}

foreach ($bundle in $bundles) {
    Send-CosObject $bundle 'public,max-age=31536000,immutable'
}
Send-CosObject $manifestFile 'no-cache'
Send-CosObject $hashFile 'no-cache'

foreach ($file in @($manifestFile, $hashFile, @($bundles)[0])) {
    $url = "$publicRoot/$($file.Name)"
    try {
        $response = Invoke-WebRequest -Uri $url -Method Head -TimeoutSec 30 -MaximumRedirection 0 -UseBasicParsing
        if ([long] @($response.Headers['Content-Length'])[0] -ne $file.Length) {
            throw 'COS returned a different object length.'
        }
    } catch {
        throw "Anonymous COS read failed for $url. GameNetty.version has not been updated. $($_.Exception.Message)"
    }
}

Send-CosObject $versionFile 'no-cache,no-store,max-age=0'
$versionUrl = "$publicRoot/GameNetty.version"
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

Write-Output "Published GameNetty $version at $versionUrl"
