# Run in Windows PowerShell 5.1 after changing either source font.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore
$directory = (Resolve-Path "$PSScriptRoot/../Unity/Assets/HotUpdate/Reference").Path
$primary = New-Object Windows.Media.GlyphTypeface ([uri]"$directory/Magic.ttf")
$source = New-Object Windows.Media.GlyphTypeface ([uri]"$directory/AdventureFont.ttf")
$glyphs = New-Object 'System.Collections.Generic.HashSet[uint16]'
[void]$glyphs.Add(0)
$required = foreach ($entry in $source.CharacterToGlyphMap.GetEnumerator()) {
    if ($entry.Value -ne 0 -and !$primary.CharacterToGlyphMap[$entry.Key]) {
        [void]$glyphs.Add($entry.Value)
        $entry.Key
    }
}
$tempFont = Join-Path ([IO.Path]::GetTempPath()) ("GameNetty-" + [guid]::NewGuid() + ".ttf")
try {
    [IO.File]::WriteAllBytes($tempFont, $source.ComputeSubset($glyphs))
    $fallback = New-Object Windows.Media.GlyphTypeface ([uri]$tempFont)
    foreach ($codepoint in $required) {
        if (!$fallback.CharacterToGlyphMap[$codepoint]) { throw "Missing fallback codepoint $codepoint" }
    }
    [IO.File]::Copy($tempFont, "$directory/AdventureFallback.ttf", $true)
    Write-Output "Verified $($required.Count) fallback codepoints."
} finally {
    Remove-Item -LiteralPath $tempFont -ErrorAction SilentlyContinue
}
