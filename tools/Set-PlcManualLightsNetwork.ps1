param(
    [Parameter(Mandatory = $true)][string]$InputPath,
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $InputPath).ProviderPath
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ($source -eq $destination) { throw 'Use a separate output file to preserve the original export.' }

$sourceText = [System.IO.File]::ReadAllText($source)
$document = [System.Xml.XmlDocument]::new()
$document.LoadXml($sourceText)
$fc = $document.SelectSingleNode("/Document/SW.Blocks.FC[AttributeList/Name='02_Activaciones']")
if ($null -eq $fc) { throw 'Expected an export of 02_Activaciones.' }

$networks = $fc.SelectNodes('ObjectList/SW.Blocks.CompileUnit/AttributeList/NetworkSource')
$network = $networks.Item($networks.Count - 1)
if ($null -eq $network) { throw 'No lighting network found.' }

# The exported June and July programs differ in their camera trigger timing.
# Only replace the verified final three-coil network; preserve every other byte of the XML body.
$replacement = @'
<NetworkSource><FlgNet xmlns="http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5">
  <Parts>
    <Call UId="21">
      <CallInfo Name="FC_ManualLights" BlockType="FC" />
    </Call>
  </Parts>
  <Wires>
    <Wire UId="22">
      <Powerrail />
      <NameCon UId="21" Name="en" />
    </Wire>
  </Wires>
</FlgNet></NetworkSource>
'@
$expected = [System.Xml.XmlDocument]::new()
$expected.LoadXml($replacement)
if ($network.OuterXml -ne $expected.DocumentElement.OuterXml) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $digest = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($network.OuterXml))).Replace('-', '')
    } finally { $sha.Dispose() }
    if ($digest -ne '835F204E1F121E32334CDC29392BFC2F11599A97D028BCD145899530A4B5A362') {
        throw 'The output network differs from the laboratory exports. Review its wiring before replacing it.'
    }

    $matchesXml = [regex]::Matches($sourceText, '(?s)<NetworkSource>.*?</NetworkSource>')
    if ($matchesXml.Count -ne $networks.Count) { throw 'Unexpected network XML format.' }
    $last = $matchesXml[$matchesXml.Count - 1]
    $newline = if ($sourceText.Contains("`r`n")) { "`r`n" } else { "`n" }
    $replacement = $replacement.Replace("`r`n", "`n").Replace("`n", $newline)
    $sourceText = $sourceText.Remove($last.Index, $last.Length).Insert($last.Index, $replacement)
}

$bytes = [System.IO.File]::ReadAllBytes($source)
$hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
[System.IO.File]::WriteAllText($destination, $sourceText, [Text.UTF8Encoding]::new($hasBom))
