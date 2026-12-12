param(
  [Parameter(Mandatory=$true)][string]$Job
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'SpriteBaker.cs') -ReferencedAssemblies System.Drawing
$spec = Get-Content -LiteralPath $Job -Raw -Encoding UTF8 | ConvertFrom-Json
$blue = @($spec.pairs | ForEach-Object { $_.blue })
$black = @($spec.pairs | ForEach-Object { $_.black })
if ($spec.crop) {
  $crop = [int[]]@($spec.crop)
} else {
  $crop = [int[]]@([SpriteBaker]::Calibrate($blue[0], $black[0], [double]$spec.char_height_m, [int]$spec.size,
                                        [int]$spec.char_height_px, [int]$spec.ground_px))
}
Write-Output ("crop " + ($crop -join ","))
$cropFile = if ($spec.crop_file) { [string]$spec.crop_file } else { $Job + ".crop.txt" }
[System.IO.File]::WriteAllText($cropFile, ($crop -join ","))
[SpriteBaker]::Bake([string[]]$blue, [string[]]$black, $crop, [int]$spec.size, [string]$spec.out)
Write-Output ("baked " + $spec.out + " " + $blue.Count + " frames")
