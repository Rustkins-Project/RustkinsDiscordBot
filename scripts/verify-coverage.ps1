param(
    [Parameter(Mandatory = $true)]
    [string] $ReportPath,
    [double] $MinimumLineRate = 0.80,
    [double] $MinimumBranchRate = 0.65,
    [double] $MinimumApiLineRate = 0.65,
    [double] $MinimumApiBranchRate = 0.55
)

$ErrorActionPreference = 'Stop'
$culture = [System.Globalization.CultureInfo]::InvariantCulture
[xml] $report = Get-Content -LiteralPath $ReportPath

function Convert-Rate([object] $value) {
    return [double]::Parse([string] $value, $culture)
}

function Assert-MinimumRate(
    [string] $label,
    [double] $actual,
    [double] $minimum
) {
    $actualPercent = $actual.ToString('P1', $culture)
    $minimumPercent = $minimum.ToString('P1', $culture)
    Write-Host "$label coverage: $actualPercent (minimum: $minimumPercent)"
    if ($actual -lt $minimum) {
        throw "$label coverage is $actualPercent, below the required $minimumPercent."
    }
}

$coverage = $report.coverage
$api = @($coverage.packages.package) | Where-Object { $_.name -eq 'RustkinsDiscordBot.Api' }
if ($null -eq $api) {
    throw 'The merged report does not contain the RustkinsDiscordBot.Api assembly.'
}

Assert-MinimumRate 'Overall line' (Convert-Rate $coverage.'line-rate') $MinimumLineRate
Assert-MinimumRate 'Overall branch' (Convert-Rate $coverage.'branch-rate') $MinimumBranchRate
Assert-MinimumRate 'API line' (Convert-Rate $api.'line-rate') $MinimumApiLineRate
Assert-MinimumRate 'API branch' (Convert-Rate $api.'branch-rate') $MinimumApiBranchRate
