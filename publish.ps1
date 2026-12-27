<#
.SYNOPSIS
  Tests, packs and pushes both libraries to the public Nullref NuGet feed.
.DESCRIPTION
  The feed (bucket, Terraform state, Sleet version) belongs to Nullref.Common.
  This script reads it from the nuget-feed folder of that repository.
.EXAMPLE
  .\publish.ps1 -PackOnly
.EXAMPLE
  .\publish.ps1
#>
[CmdletBinding()]
param(
    [string]$Version = [DateTime]::UtcNow.ToString('yyyy.MMdd.HHmm'),
    [string]$FeedDirectory = (Join-Path $PSScriptRoot '..\Nullref.Common\nuget-feed'),
    [string]$AwsProfile = 'nullref',
    [switch]$PackOnly,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'

function Assert-Success([string]$Step) {
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit code $LASTEXITCODE)." }
}

$names = 'Nullref.Analyzers.CommandQueryGenerator', 'Nullref.Analyzers.DesignRules'
$work = Join-Path ([IO.Path]::GetTempPath()) "nullref-publish-$Version-$PID"
$packages = Join-Path $work 'packages'
New-Item -ItemType Directory -Force $packages | Out-Null

dotnet test (Join-Path $PSScriptRoot 'src\Nullref.CommandQueryGenerator.sln') -c Release --nologo -v quiet
Assert-Success 'Tests'

# GeneratePackageOnBuild is off because it stops "dotnet pack" from building first.
foreach ($name in $names) {
    dotnet pack (Join-Path $PSScriptRoot "src\$name\$name.csproj") -c Release --nologo -v quiet `
        "-p:BuildTimestamp=$Version" "-p:PackageOutputPath=$packages" -p:GeneratePackageOnBuild=false
    Assert-Success "Packing $name"
}

Write-Host "Packed $($names -join ', ') $Version in $packages"
if ($PackOnly) { return }

$feed = (Resolve-Path $FeedDirectory).Path
$outputs = @{}
foreach ($key in 'bucket_name', 'region', 'base_uri') {
    $outputs[$key] = terraform "-chdir=$(Join-Path $feed 'infra')" output -raw $key
    Assert-Success "Reading Terraform output $key"
}
if (-not $Yes) {
    $answer = Read-Host "Publish PUBLICLY to $($outputs.base_uri)? Type yes"
    if ($answer -ne 'yes') { Write-Host 'Nothing published.'; return }
}

$config = Join-Path $work 'sleet.json'
@{ sources = @(@{
    name        = 'nullref'
    type        = 's3'
    bucketName  = $outputs.bucket_name
    region      = $outputs.region
    profileName = $AwsProfile
    path        = "https://s3.amazonaws.com/$($outputs.bucket_name)/"
    baseURI     = $outputs.base_uri
}) } | ConvertTo-Json -Depth 3 | Set-Content $config -Encoding ascii

# The local tool manifest that pins Sleet is found from the current directory.
Push-Location $feed
try {
    dotnet tool restore | Out-Null
    Assert-Success 'Restoring Sleet'
    dotnet tool run sleet -- push $packages --config $config --source nullref
    Assert-Success 'sleet push'
}
finally { Pop-Location }
