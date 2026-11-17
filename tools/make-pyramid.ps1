<#
.SYNOPSIS
    Writes assets/models/pyramid.gltf: a small glTF 2.0 model with its buffer embedded.

.DESCRIPTION
    The engine needed a real glTF file to load, and a real glTF file is somebody's work. Rather
    than take one and carry its license, this generates one — four triangular sides and a square
    base, flat-shaded, with texture coordinates — so the repository owns every byte of it and
    there is nothing to attribute.

    It is deliberately a different shape from the cube the demo builds in C#, so that a screenshot
    says which mesh came from a file and which did not.

    The buffer is a base64 data URI rather than a side-car .bin, which keeps the model to one file
    and exercises the loader's data-URI path at the same time.

.PARAMETER Out
    Where to write. Defaults to assets/models/pyramid.gltf in this script's repository.

.PARAMETER Half
    Half the width and half the height of the pyramid.

.EXAMPLE
    ./tools/make-pyramid.ps1
#>
[CmdletBinding()]
param(
    [string]$Out = (Join-Path (Split-Path -Parent $PSScriptRoot) 'assets/models/pyramid.gltf'),
    [double]$Half = 0.35
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$positions = New-Object System.Collections.Generic.List[double]
$normals = New-Object System.Collections.Generic.List[double]
$uvs = New-Object System.Collections.Generic.List[double]

# Every face gets its own three vertices so the normals stay flat: a shared vertex can only carry
# one normal, and averaging them would round the edges off a shape whose edges are the point.
function Add-Face {
    param(
        [double]$ax, [double]$ay, [double]$az,
        [double]$bx, [double]$by, [double]$bz,
        [double]$cx, [double]$cy, [double]$cz,
        [double]$u0, [double]$v0,
        [double]$u1, [double]$v1,
        [double]$u2, [double]$v2
    )

    $ux = $bx - $ax; $uy = $by - $ay; $uz = $bz - $az
    $vx = $cx - $ax; $vy = $cy - $ay; $vz = $cz - $az

    $nx = ($uy * $vz) - ($uz * $vy)
    $ny = ($uz * $vx) - ($ux * $vz)
    $nz = ($ux * $vy) - ($uy * $vx)

    $length = [Math]::Sqrt(($nx * $nx) + ($ny * $ny) + ($nz * $nz))
    if ($length -eq 0) { throw 'a degenerate face has no normal' }
    $nx /= $length; $ny /= $length; $nz /= $length

    $script:positions.AddRange([double[]]@($ax, $ay, $az, $bx, $by, $bz, $cx, $cy, $cz))
    $script:normals.AddRange([double[]]@($nx, $ny, $nz, $nx, $ny, $nz, $nx, $ny, $nz))
    $script:uvs.AddRange([double[]]@($u0, $v0, $u1, $v1, $u2, $v2))
}

$h = $Half

# Apex at the top, a square base below it. Wound counter-clockwise seen from outside, which is
# what puts the normals outwards and the front faces towards a viewer.
Add-Face 0 $h 0   (-$h) (-$h) $h     $h (-$h) $h       0.5 0  0 1  1 1
Add-Face 0 $h 0   $h (-$h) $h        $h (-$h) (-$h)    0.5 0  0 1  1 1
Add-Face 0 $h 0   $h (-$h) (-$h)     (-$h) (-$h) (-$h) 0.5 0  0 1  1 1
Add-Face 0 $h 0   (-$h) (-$h) (-$h)  (-$h) (-$h) $h    0.5 0  0 1  1 1
Add-Face (-$h) (-$h) $h   (-$h) (-$h) (-$h)  $h (-$h) (-$h)  0 0  0 1  1 1
Add-Face (-$h) (-$h) $h   $h (-$h) (-$h)     $h (-$h) $h     0 0  1 1  1 0

$vertexCount = $positions.Count / 3

$bytes = New-Object System.Collections.Generic.List[byte]
function Add-Floats([System.Collections.Generic.List[double]]$values) {
    foreach ($value in $values) {
        $script:bytes.AddRange([System.BitConverter]::GetBytes([float]$value))
    }
}

$positionOffset = 0
Add-Floats $positions
$normalOffset = $bytes.Count
Add-Floats $normals
$uvOffset = $bytes.Count
Add-Floats $uvs
$indexOffset = $bytes.Count
for ($i = 0; $i -lt $vertexCount; $i++) {
    $bytes.AddRange([System.BitConverter]::GetBytes([uint16]$i))
}

# glTF wants each accessor's offset aligned to its component size. Checked rather than assumed,
# because the failure is a model that loads in one viewer and not another.
foreach ($offset in @($positionOffset, $normalOffset, $uvOffset, $indexOffset)) {
    if ($offset % 4 -ne 0) { throw "buffer view offset $offset is not four-byte aligned" }
}

$xs = @(); $ys = @(); $zs = @()
for ($i = 0; $i -lt $positions.Count; $i += 3) {
    $xs += $positions[$i]
    $ys += $positions[$i + 1]
    $zs += $positions[$i + 2]
}

$minimum = @(
    ($xs | Measure-Object -Minimum).Minimum,
    ($ys | Measure-Object -Minimum).Minimum,
    ($zs | Measure-Object -Minimum).Minimum
)
$maximum = @(
    ($xs | Measure-Object -Maximum).Maximum,
    ($ys | Measure-Object -Maximum).Maximum,
    ($zs | Measure-Object -Maximum).Maximum
)

# The model carries its own texture, embedded the same way its buffer is. A surface authored in a
# modeling tool is mostly textures, so a model with none of them would not exercise the half of
# material loading that matters — and a texture beside the file would be a second thing to ship.
Add-Type -AssemblyName System.Drawing

$tileSize = 8
$textureSize = 64
$bitmap = New-Object System.Drawing.Bitmap $textureSize, $textureSize
try {
    $pale = [System.Drawing.Color]::FromArgb(255, 232, 226, 214)
    $dark = [System.Drawing.Color]::FromArgb(255, 176, 166, 152)

    for ($y = 0; $y -lt $textureSize; $y++) {
        for ($x = 0; $x -lt $textureSize; $x++) {
            $even = ((([int][Math]::Floor($x / $tileSize)) + ([int][Math]::Floor($y / $tileSize))) % 2) -eq 0
            $bitmap.SetPixel($x, $y, $(if ($even) { $pale } else { $dark }))
        }
    }

    $stream = New-Object System.IO.MemoryStream
    try {
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $textureBase64 = [Convert]::ToBase64String($stream.ToArray())
    }
    finally { $stream.Dispose() }
}
finally { $bitmap.Dispose() }

$model = [ordered]@{
    asset       = [ordered]@{
        version   = '2.0'
        generator = 'AbyssEngine tools/make-pyramid.ps1'
    }
    scene       = 0
    scenes      = @([ordered]@{ name = 'Pyramid'; nodes = @(0) })
    nodes       = @([ordered]@{ name = 'Pyramid'; mesh = 0 })
    meshes      = @([ordered]@{
            name       = 'Pyramid'
            primitives = @([ordered]@{
                    attributes = [ordered]@{ POSITION = 0; NORMAL = 1; TEXCOORD_0 = 2 }
                    indices    = 3
                    material   = 0
                })
        })
    materials   = @([ordered]@{
            name                 = 'Stone'
            pbrMetallicRoughness = [ordered]@{
                baseColorFactor  = @(0.82, 0.80, 0.76, 1.0)
                baseColorTexture = [ordered]@{ index = 0 }
                metallicFactor   = 0.0
                roughnessFactor  = 0.75
            }
        })
    textures    = @([ordered]@{ sampler = 0; source = 0 })
    samplers    = @([ordered]@{ magFilter = 9729; minFilter = 9987; wrapS = 10497; wrapT = 10497 })
    images      = @([ordered]@{
            name = 'StoneTiles'
            uri  = 'data:image/png;base64,' + $textureBase64
        })
    accessors   = @(
        [ordered]@{ bufferView = 0; componentType = 5126; count = $vertexCount; type = 'VEC3'; min = $minimum; max = $maximum }
        [ordered]@{ bufferView = 1; componentType = 5126; count = $vertexCount; type = 'VEC3' }
        [ordered]@{ bufferView = 2; componentType = 5126; count = $vertexCount; type = 'VEC2' }
        [ordered]@{ bufferView = 3; componentType = 5123; count = $vertexCount; type = 'SCALAR' }
    )
    bufferViews = @(
        [ordered]@{ buffer = 0; byteOffset = $positionOffset; byteLength = ($normalOffset - $positionOffset); target = 34962 }
        [ordered]@{ buffer = 0; byteOffset = $normalOffset; byteLength = ($uvOffset - $normalOffset); target = 34962 }
        [ordered]@{ buffer = 0; byteOffset = $uvOffset; byteLength = ($indexOffset - $uvOffset); target = 34962 }
        [ordered]@{ buffer = 0; byteOffset = $indexOffset; byteLength = ($bytes.Count - $indexOffset); target = 34963 }
    )
    buffers     = @(
        [ordered]@{
            byteLength = $bytes.Count
            uri        = 'data:application/octet-stream;base64,' + [Convert]::ToBase64String($bytes.ToArray())
        }
    )
}

$directory = Split-Path -Parent $Out
if (-not (Test-Path $directory)) { New-Item -ItemType Directory -Force $directory | Out-Null }

$json = ($model | ConvertTo-Json -Depth 12).Replace("`r`n", "`n")
[System.IO.File]::WriteAllText($Out, $json + "`n")

Write-Host "wrote $Out"
Write-Host "  $vertexCount vertices, $($vertexCount / 3) triangles, $($bytes.Count) bytes of buffer"
