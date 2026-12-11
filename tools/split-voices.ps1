# Splits each character's ElevenLabs recording (voice-takes\<id>.mp3) into one file per line in sounds\voice,
# using the line order in tools\voices.txt. Run from anywhere after building tools\bin\tools.exe.
$root = Split-Path $PSScriptRoot
$takes = Join-Path $root 'voice-takes'
$out = Join-Path $root 'sounds\voice'
New-Item -ItemType Directory -Force $out | Out-Null
foreach ($line in Get-Content (Join-Path $PSScriptRoot 'voices.txt')) {
  if ($line -match '^\s*#' -or $line.Trim() -eq '') { continue }
  $parts = $line -split '\|'
  $id = $parts[0].Trim()
  $keys = $parts[2].Trim() -split '\s+'
  $file = Join-Path $takes "$id.mp3"
  if (-not (Test-Path $file)) { "-- ${id}: no recording yet"; continue }
  "== $id ($($keys.Count) lines)"
  & "$PSScriptRoot\bin\tools.exe" split $file $out ($id -split "\+")[0] @keys
}


# The man owner's take has almost no pause between "DASHER!" and "Gotcha!" but one inside the phone line,
# so those five lines are cut by hand (times in seconds into owner_man.mp3).
$man = Join-Path $takes 'owner_man.mp3'
if (Test-Path $man) {
  foreach ($c in @(@('dasher', 35.78, 36.75), @('gotcha', 37.15, 39.10), @('timetovet', 40.05, 41.20),
                   @('timetogroomer', 41.85, 43.15), @('missed', 43.90, 47.30))) {
    & "$PSScriptRoot\bin\tools.exe" cut $man (Join-Path $out "owner_man_$($c[0]).wav") $c[1] $c[2] 0 0.01
  }
}

# The toddler's "Doggy!" is Kahlan (said "Kaylan") at about two, from the family recording "39 hi-from-kahlan.mp3".
$kid = Join-Path (Split-Path $root) '39 hi-from-kahlan.mp3'
if (Test-Path $kid) { & "$PSScriptRoot\bin\tools.exe" cut $kid (Join-Path $out 'toddler_doggy.wav') 123.35 124.70 0 0.02 }
