# Erzeugt assets/poe2-anoints.json: Passiv-Punkt -> Delirium-Zutaten und Wirkung, aus den Baumdaten von Path of Building.
# Nach einem neuen Baum die Version anpassen und erneut ausfuehren.
param([string]$Version = '0_5')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
$web = New-Object Net.WebClient
$web.Encoding = [Text.Encoding]::UTF8
$json = New-Object Web.Script.Serialization.JavaScriptSerializer
$json.MaxJsonLength = [int]::MaxValue
$tree = $json.DeserializeObject($web.DownloadString("https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/dev/src/TreeData/$Version/tree.json"))
$result = New-Object 'System.Collections.Generic.SortedDictionary[string,object]'
foreach ($node in $tree['nodes'].Values) {
    if ($node.ContainsKey('recipe') -and $node.ContainsKey('name')) {
        $result[$node['name']] = @{ Recipe = $node['recipe']; Stats = $node['stats'] }
    }
}
$target = Join-Path (Split-Path $PSScriptRoot) 'assets/poe2-anoints.json'
[IO.File]::WriteAllText($target, $json.Serialize($result), (New-Object Text.UTF8Encoding $false))
"$($result.Count) Punkte"
