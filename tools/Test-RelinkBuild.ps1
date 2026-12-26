# Read-only comparison with Dual Skill Bar 0.7.5 AI / Steam 2.1.1.
# Run in the game's directory or supply the path to the executable.
param([string]$Path = 'granblue_fantasy_relink.exe')

$ErrorActionPreference = 'Stop'
$reference = '05D5145ACE3A6F8CB42DFB2FF0FC83BA4607DD821BC5A701F4DEC124F5642F92'
$file = Get-Item -LiteralPath $Path
if ($file.PSIsContainer -or $file.Length -lt 512 -or $file.Length -gt 512MB) {
    throw 'Expected the 64-bit Relink executable.'
}
$bytes = [IO.File]::ReadAllBytes($file.FullName)
$sha = [Security.Cryptography.SHA256]::Create()

function Get-RelinkDigest([byte[]]$Data, [int]$Start, [int]$Length) {
    [BitConverter]::ToString($sha.ComputeHash($Data, $Start, $Length)).Replace('-', '')
}

function Compare-RelinkSites([string]$Label, [string]$Section, [int[]]$Sites, [string]$Expected) {
    $s = $sections[$Section]
    $sample = New-Object byte[] ($Sites.Count * 64)
    for ($i = 0; $i -lt $Sites.Count; $i++) {
        $delta = $Sites[$i] - $s.Rva
        if ($delta -lt 0 -or $delta + 64 -gt $s.RawSize -or $delta + 64 -gt $s.VirtualSize) {
            return "$Label ($($Sites.Count)) OUT OF RANGE"
        }
        [Array]::Copy($bytes, [int]($s.Offset + $delta), $sample, $i * 64, 64)
    }
    $digest = Get-RelinkDigest $sample 0 $sample.Length
    $result = if ($digest -eq $Expected) { 'MATCH' } else { 'DIFFERENT' }
    "$Label ($($Sites.Count)) $result"
}

try {
    $hash = Get-RelinkDigest $bytes 0 $bytes.Length
    'Dual Skill Bar 0.7.5 AI / Steam 2.1.1 reference'
    "File size $($bytes.Length) bytes"
    "EXE SHA-256 $hash"
    if ($hash -eq $reference) { 'Known executable' } else { 'Unknown executable - review required' }

    $pe = [BitConverter]::ToUInt32($bytes, 60)
    if ([BitConverter]::ToUInt16($bytes, 0) -ne 0x5A4D -or $pe -gt $bytes.Length - 64 -or
        [BitConverter]::ToUInt32($bytes, $pe) -ne 0x4550 -or
        [BitConverter]::ToUInt16($bytes, $pe + 4) -ne 0x8664 -or
        [BitConverter]::ToUInt16($bytes, $pe + 24) -ne 0x20B) { throw 'Expected an x64 PE image.' }
    $count = [BitConverter]::ToUInt16($bytes, $pe + 6)
    $table = $pe + 24 + [BitConverter]::ToUInt16($bytes, $pe + 20)
    if ($count -gt 96 -or $table + 40 * $count -gt $bytes.Length) { throw 'Invalid PE section table.' }
    'Preferred base 0x{0:X}' -f [BitConverter]::ToUInt64($bytes, $pe + 48)
    $sections = @{}
    for ($i = 0; $i -lt $count; $i++) {
        $p = $table + 40 * $i
        $name = [Text.Encoding]::ASCII.GetString($bytes, $p, 8).TrimEnd([char]0)
        if ($name -notin '.text', '.rdata', '.data', '.pdata') { continue }
        $s = @{
            VirtualSize = [BitConverter]::ToUInt32($bytes, $p + 8)
            Rva = [BitConverter]::ToUInt32($bytes, $p + 12)
            RawSize = [BitConverter]::ToUInt32($bytes, $p + 16)
            Offset = [BitConverter]::ToUInt32($bytes, $p + 20)
        }
        if ($sections.ContainsKey($name) -or $s.Offset + $s.RawSize -gt $bytes.Length) { throw 'Invalid PE section.' }
        $sections[$name] = $s
        $digest = Get-RelinkDigest $bytes $s.Offset $s.RawSize
        '{0} RVA 0x{1:X} virtual size 0x{2:X} SHA-256 {3}' -f $name, $s.Rva, $s.VirtualSize, $digest
    }
    foreach ($name in '.text', '.rdata', '.data', '.pdata') {
        if (!$sections.ContainsKey($name)) {
            "Missing section $name - cannot compare this layout."
            return
        }
    }

    # SHA-256 of the first 64 on-disk bytes at each listed RVA, in order.
    Compare-RelinkSites 'Original AI edition hooks' '.text' @(
        0x32a710,0x950700,0x9f1e20,0xa56460,0xbedc00,0xc97af4,0xca006f,0xcb476b,
        0x23af6e0,0x25fa650,0x25fd4a0,0x2a47370,0x3ab19b0,0x3ab2080,0x3ee8c20,0x3eee420,
        0x3eeec30,0x420c320,0x420ca90,0x420cd30,0x420d000,0x420d1e0,0x420e830,0x420eaa0
    ) '29c343bcc4dfec7ad0f287a67ded001fc8b457d4a6e3bf30a99acd73491f48bd'
    Compare-RelinkSites 'Additional player hooks' '.text' @(0x1fec390,0x22393f0) 'aa056938e08f55c4a02a87f5b664ab56340d43ab82cb0c767ad544ec05e8fd9d'
    Compare-RelinkSites 'Native functions' '.text' @(
        0x2aee90,0x2dba70,0x9cc860,0x9dbc70,0xa0b1f0,0xaa2d40,0xc7b720,0xc7bc30,0xcb4ce0,0xcb4f00,
        0x23b34f0,0x23b3fe0,0x23b40d0,0x2676430,0x2a53260,0x2a594f0,0x2a59d60,0x39e87a0,0x3a00230,
        0x3a040d0,0x3a0b130,0x3ec8ba0
    ) 'f91f24d8a86b79fb7fd06030a7914fb4add5a2e361d8c4de004297d24d1f5c98'
    Compare-RelinkSites 'UI tables' '.rdata' @(
        0x5acc118,0x5accf58,0x5b95e58,0x5fd91d8,0x60733f8,0x6073c80,0x6105290,0x61059e0,0x6254de8
    ) '68567fafb799c25d567dca3e2589547d7914d36883635b374601c863fb9d37de'
    'Static comparison only. No game files changed. No runtime hooks tested.'
}
finally { $sha.Dispose() }
