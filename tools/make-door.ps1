<#
.SYNOPSIS
    Writes the sample's models/door.gltf: a door that opens and closes, a glTF 2.0 model with its
    buffer embedded.

.DESCRIPTION
    The engine needed a model whose clips move its nodes rather than a skin's joints, and a model
    somebody made is somebody's work. So this generates one, as tools/make-pyramid.ps1 generates
    the pyramid, and the repository owns every byte of it.

    A frame, two posts and a lintel, and a panel hanging from a hinge: a node of its own at the
    panel's edge, which the clips turn. Two clips:

    - Open, a quarter turn in 0.8 seconds, as a cubic spline whose tangents are zero, so it starts
      and ends gently, and which is what makes a cubic spline's import tested by a file.
    - Close, straight back in 0.6 seconds, linear.

.PARAMETER Out
    Where to write. Defaults to the sample's assets/models/door.gltf.

.EXAMPLE
    ./tools/make-door.ps1
#>
[CmdletBinding()]
param(
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Worked out here rather than as the default: Windows PowerShell 5.1 has no $PSScriptRoot yet while
# it reads a parameter's default.
if ($Out -eq '') {
    $Out = Join-Path (Split-Path -Parent $PSScriptRoot) 'dotnet/samples/Abyss.Orbit/assets/models/door.gltf'
}

$bytes = New-Object System.Collections.Generic.List[byte]
$views = New-Object System.Collections.Generic.List[object]
$accessors = New-Object System.Collections.Generic.List[object]

# A view of what is added, four-byte aligned, as glTF wants each accessor's offset to be.
function Add-View([byte[]]$data, $target) {
    while ($script:bytes.Count % 4 -ne 0) { $script:bytes.Add(0) }
    $view = [ordered]@{ buffer = 0; byteOffset = $script:bytes.Count; byteLength = $data.Length }
    if ($null -ne $target) { $view.target = $target }
    $script:bytes.AddRange($data)
    $script:views.Add($view)
    return $script:views.Count - 1
}

function Add-Accessor($accessor) {
    $script:accessors.Add($accessor)
    return $script:accessors.Count - 1
}

function Get-Floats([double[]]$values) {
    $out = New-Object System.Collections.Generic.List[byte]
    foreach ($value in $values) { $out.AddRange([System.BitConverter]::GetBytes([float]$value)) }
    return , $out.ToArray()
}

# Boxes as one mesh, each face four corners of its own, so its normals stay flat. A box is its
# middle and its size: x, y, z, then width, height, depth.
function Add-Boxes([double[][]]$boxes) {
    $positions = New-Object System.Collections.Generic.List[double]
    $normals = New-Object System.Collections.Generic.List[double]
    $indices = New-Object System.Collections.Generic.List[uint16]

    # Each face: its normal, then its corners counter-clockwise seen from outside.
    $faces = @(
        @(@(1, 0, 0), @(@(1, -1, -1), @(1, 1, -1), @(1, 1, 1), @(1, -1, 1))),
        @(@(-1, 0, 0), @(@(-1, -1, 1), @(-1, 1, 1), @(-1, 1, -1), @(-1, -1, -1))),
        @(@(0, 1, 0), @(@(-1, 1, -1), @(-1, 1, 1), @(1, 1, 1), @(1, 1, -1))),
        @(@(0, -1, 0), @(@(-1, -1, 1), @(-1, -1, -1), @(1, -1, -1), @(1, -1, 1))),
        @(@(0, 0, 1), @(@(-1, -1, 1), @(1, -1, 1), @(1, 1, 1), @(-1, 1, 1))),
        @(@(0, 0, -1), @(@(1, -1, -1), @(-1, -1, -1), @(-1, 1, -1), @(1, 1, -1)))
    )

    foreach ($box in $boxes) {
        foreach ($face in $faces) {
            $base = [uint16]($positions.Count / 3)
            foreach ($corner in $face[1]) {
                $positions.Add($box[0] + $corner[0] * $box[3] / 2)
                $positions.Add($box[1] + $corner[1] * $box[4] / 2)
                $positions.Add($box[2] + $corner[2] * $box[5] / 2)
                $normals.AddRange([double[]]$face[0])
            }
            $indices.AddRange([uint16[]]@($base, ($base + 1), ($base + 2), $base, ($base + 2), ($base + 3)))
        }
    }

    $count = $positions.Count / 3
    $minimum = @(); $maximum = @()
    for ($axis = 0; $axis -lt 3; $axis++) {
        $values = for ($i = $axis; $i -lt $positions.Count; $i += 3) { $positions[$i] }
        $minimum += [Math]::Round(($values | Measure-Object -Minimum).Minimum, 6)
        $maximum += [Math]::Round(($values | Measure-Object -Maximum).Maximum, 6)
    }

    $indexBytes = New-Object System.Collections.Generic.List[byte]
    foreach ($index in $indices) { $indexBytes.AddRange([System.BitConverter]::GetBytes($index)) }

    return [ordered]@{
        POSITION = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats $positions.ToArray()) 34962); componentType = 5126; count = $count; type = 'VEC3'; min = $minimum; max = $maximum })
        NORMAL   = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats $normals.ToArray()) 34962); componentType = 5126; count = $count; type = 'VEC3' })
        indices  = Add-Accessor ([ordered]@{ bufferView = (Add-View $indexBytes.ToArray() 34963); componentType = 5123; count = $indices.Count; type = 'SCALAR' })
    }
}

$frame = Add-Boxes @(
    [double[]]@(-0.575, 1.1, 0, 0.15, 2.2, 0.2),
    [double[]]@(0.575, 1.1, 0, 0.15, 2.2, 0.2),
    [double[]]@(0, 2.275, 0, 1.3, 0.15, 0.2)
)
# The panel from the hinge out, and its handle near the far edge.
$panel = Add-Boxes @(
    [double[]]@(0.5, 1.05, 0, 1.0, 2.1, 0.06),
    [double[]]@(0.88, 1.0, 0.06, 0.08, 0.08, 0.06)
)

# A quarter turn about Y, as x, y, z, w.
$s = [Math]::Sqrt(0.5)
$shut = @(0, 0, 0, 1)
$open = @(0, (-$s), 0, $s)
$none = @(0, 0, 0, 0)

# A cubic spline keeps an in-tangent, the value and an out-tangent for each key, in that order.
$openTimes = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats @(0, 0.8)) $null); componentType = 5126; count = 2; type = 'SCALAR'; min = @(0); max = @(0.8) })
$openValues = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats ($none + $shut + $none + $none + $open + $none)) $null); componentType = 5126; count = 6; type = 'VEC4' })
$closeTimes = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats @(0, 0.6)) $null); componentType = 5126; count = 2; type = 'SCALAR'; min = @(0); max = @(0.6) })
$closeValues = Add-Accessor ([ordered]@{ bufferView = (Add-View (Get-Floats ($open + $shut)) $null); componentType = 5126; count = 2; type = 'VEC4' })

$model = [ordered]@{
    asset       = [ordered]@{ version = '2.0'; generator = 'AbyssEngine tools/make-door.ps1' }
    scene       = 0
    scenes      = @([ordered]@{ name = 'Door'; nodes = @(0) })
    nodes       = @(
        [ordered]@{ name = 'Door'; children = @(1, 2) }
        [ordered]@{ name = 'Frame'; mesh = 0 }
        [ordered]@{ name = 'Hinge'; translation = @(-0.5, 0, 0); children = @(3) }
        [ordered]@{ name = 'Panel'; mesh = 1 }
    )
    meshes      = @(
        [ordered]@{ name = 'Frame'; primitives = @([ordered]@{ attributes = [ordered]@{ POSITION = $frame.POSITION; NORMAL = $frame.NORMAL }; indices = $frame.indices; material = 0 }) }
        [ordered]@{ name = 'Panel'; primitives = @([ordered]@{ attributes = [ordered]@{ POSITION = $panel.POSITION; NORMAL = $panel.NORMAL }; indices = $panel.indices; material = 1 }) }
    )
    materials   = @(
        [ordered]@{ name = 'Stone'; pbrMetallicRoughness = [ordered]@{ baseColorFactor = @(0.42, 0.44, 0.48, 1.0); metallicFactor = 0.0; roughnessFactor = 0.9 } }
        [ordered]@{ name = 'Wood'; pbrMetallicRoughness = [ordered]@{ baseColorFactor = @(0.45, 0.29, 0.16, 1.0); metallicFactor = 0.0; roughnessFactor = 0.7 } }
    )
    animations  = @(
        [ordered]@{ name = 'Open'; samplers = @([ordered]@{ input = $openTimes; output = $openValues; interpolation = 'CUBICSPLINE' }); channels = @([ordered]@{ sampler = 0; target = [ordered]@{ node = 2; path = 'rotation' } }) }
        [ordered]@{ name = 'Close'; samplers = @([ordered]@{ input = $closeTimes; output = $closeValues; interpolation = 'LINEAR' }); channels = @([ordered]@{ sampler = 0; target = [ordered]@{ node = 2; path = 'rotation' } }) }
    )
    accessors   = $accessors.ToArray()
    bufferViews = $views.ToArray()
    buffers     = @([ordered]@{ byteLength = $bytes.Count; uri = 'data:application/octet-stream;base64,' + [Convert]::ToBase64String($bytes.ToArray()) })
}

$json = $model | ConvertTo-Json -Depth 12
[System.IO.File]::WriteAllText($Out, $json + "`n", (New-Object System.Text.UTF8Encoding $false))
Write-Host "wrote $Out"
