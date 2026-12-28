# Erzeugt assets/poe2-trade-stats.json: Stat-Text der Handelsseite -> Nummer(n) dort, für die Modifier von Unikaten.
# Nach einem Patch erneut ausführen.
$ErrorActionPreference = 'Stop'
$data = Invoke-RestMethod -UserAgent 'trade-stats-update' -Uri 'https://www.pathofexile.com/api/trade2/data/stats'
$stats = [ordered]@{}
foreach ($entry in ($data.result | Where-Object id -eq 'explicit').entries) {
    if ($stats.Contains($entry.text)) { $stats[$entry.text] += ",$($entry.id)" } else { $stats[$entry.text] = $entry.id }
}
$target = Join-Path (Split-Path $PSScriptRoot) 'assets/poe2-trade-stats.json'
[IO.File]::WriteAllText($target, ($stats | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding $false))
"$($stats.Count) Stats"
