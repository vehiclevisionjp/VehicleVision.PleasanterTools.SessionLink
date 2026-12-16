param([string]$OutputPath = 'vulnerable.json')
$ErrorActionPreference = 'Stop'
# ソリューション（本体・テスト）に加えて、ソリューション外のサンプルも検査する。
$targets = @('VehicleVision.PleasanterTools.SessionLink.slnx', 'samples/PolicyTreeSample/PolicyTreeSample.csproj')
$projects = @()
$texts = @()
foreach ($target in $targets) {
    dotnet restore $target --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Package restore failed.' }
    $json = dotnet list $target package --vulnerable --include-transitive --format json
    if ($LASTEXITCODE -ne 0) { throw 'Package audit failed.' }
    $text = $json -join "`n"
    $texts += $text
    $report = $text | ConvertFrom-Json
    if ($report.problems) { throw 'Package audit reported a problem.' }
    $projects += @($report.projects)
}
[IO.File]::WriteAllText((Join-Path (Get-Location) $OutputPath), ($texts -join "`n"))
$found = @()
foreach ($project in $projects) {
    foreach ($framework in $project.frameworks) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            foreach ($vulnerability in $package.vulnerabilities) {
                $found += "$($package.id): $($vulnerability.severity) $($vulnerability.advisoryurl)"
            }
        }
    }
}
if ($found.Count -gt 0) {
    $found | Write-Output
    throw 'Vulnerable packages found.'
}
Write-Output 'No known package vulnerabilities found.'
