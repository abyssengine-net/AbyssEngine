# Shaders

A shader is a program the GPU runs to draw a surface. Write your own in WESL and draw with them through materials.

## The shaders folder

Your shaders are `.wesl` files in the `shaders` folder, beside `assets` and `scripts`. You can only create a shader there. In the Project panel, choose one from the **+** menu, or **New Lit Shader**, **New Unlit Shader** or **New UI Shader** from the right-click menu:

| Item | Description |
| --- | --- |
| **Lit Shader** | A surface lit and shadowed by the scene's lights, with a color, roughness, metalness and a cut-out cutoff. Made as `NewLitShader.wesl`. |
| **Unlit Shader** | A surface drawn in its color, ignoring lights. Made as `NewUnlitShader.wesl`. |
| **UI Shader** | A UI element, drawn above its background and image and below its text. Made as `NewUiShader.wesl`. |

A new shader draws right away. Its comments explain what the engine reads from it.

Double-click a shader to open it in your code editor. When you select it, the Inspector shows its compiled variants and its text, with **Open**.

A UI Shader draws through a UI element's **Material** section (see [UI documents](../ui/documents.md)). The rest of this page is about shaders for meshes.

## WESL

WESL is WGSL, the WebGPU shading language, with imports and switches added. Bevy's own shaders use it. Plain WGSL is valid WESL, and a `.wgsl` file in the `shaders` folder works the same way.

- **Imports** go at the top, each ending with a semicolon: `import bevy_pbr::render::forward_io::VertexOutput;`. Import several from one module with braces: `import bevy_pbr::render::{pbr_functions, pbr_types};`.
- **A switch**, `@if(NAME)`, keeps the statement, declaration, field, import or `{ ... }` block after it only when `NAME` is on. `@else` follows for when it's off. Bevy turns these on per draw, such as `VERTEX_UVS_A` for a mesh with texture coordinates.
- **Bevy's constants** come from the `constants` module: `constants::MATERIAL_BIND_GROUP`.

```wgsl
import bevy_pbr::render::forward_io::VertexOutput;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    var color = vec4<f32>(1.0);
    @if(VERTEX_COLORS)
    color = in.color;
    return color;
}
```

## What a shader takes

A mesh shader has a fragment entry point named `fragment` that takes Bevy's `VertexOutput`. It can import Bevy's shader library. For example, `bevy_pbr::render::pbr_functions` lights a surface the way the Lit Shader does.

The engine reads a material's values from the shader itself:

- **Values** are the fields of the struct at `@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform>`. Each is a 32-bit float or integer, a vector of two to four, or a 4×4 float matrix. The struct holds up to 256 bytes.
- **Defaults** come from a comment after the field, such as `speed: f32, // = 2`. Otherwise the value starts at zero. A three- or four-float vector with `color` in its name is a color. It starts white and shows a swatch in the Inspector.
- **Textures** are `texture_2d<f32>` at bindings 1, 3, 5 and 7, each with its sampler at the next binding. An empty texture slot samples white.

```wgsl
import bevy_pbr::render::{forward_io::VertexOutput, mesh_view_bindings::globals};

struct Params {
    color: vec4<f32>,   // = 0.25, 0.45, 0.9, 1
    speed: f32,         // = 2
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var color_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var color_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    var color = params.color;
    @if(VERTEX_UVS_A)
    color *= textureSample(color_texture, color_sampler, in.uv);
    let pulse = 0.75 + 0.25 * sin(globals.time * params.speed);
    return vec4<f32>(color.rgb * pulse, color.a);
}
```

A material running this shader has `color`, `speed` and `color_texture`. If the engine can't read a shader's values, it refuses the file and the log says why.

### Import your own shaders

Import another of your shaders by its path in the `shaders` folder, after `package::`:

- `import package::noise::fbm;` takes `fbm` from `noise.wesl`.
- `import package::common::noise::fbm;` takes it from `common/noise.wesl`.
- `import acme_demo::noise::fbm;` takes it from the Acme Demo package's `noise.wesl`. Use the package id with `_` for each `.`.

Inside a package, `package::` means the package's own `shaders` folder.

### Shaders from before Bevy 0.20

The engine refuses a shader written for the older Bevy composer, and the log says so. Convert each directive:

| Before | In WESL |
| --- | --- |
| `#import bevy_pbr::forward_io::VertexOutput` | `import bevy_pbr::render::forward_io::VertexOutput;`, at the top of the file |
| `#import bevy_ui::ui_vertex_output::UiVertexOutput` | `import bevy_ui_render::ui_vertex_output::UiVertexOutput;` |
| `#define_import_path my_game::noise` | Nothing. A file is imported by its path, `package::noise`. |
| `#ifdef NAME` … `#else` … `#endif` | `@if(NAME) { … } @else { … }`, or `@if(NAME)` before one statement |
| `#{MATERIAL_BIND_GROUP}` | `constants::MATERIAL_BIND_GROUP` |

Most of Bevy's library moved under `render`, such as `bevy_pbr::render::pbr_functions`. In a UI shader, each corner now has two radii, `in.border_radius_x` and `in.border_radius_y`.

## Materials that run a shader

### In the editor

1. In the Project panel, choose **Material** from the Create menu.
2. In the Inspector, pick your shader in the **Shader** list.
3. Set the values and textures. The Inspector shows a row for each value and a slot for each texture, by the shader's names.

Edits save to the material file as you make them. Give the material to entities like any material (see [Meshes and materials](meshes-and-materials.md)).

The material file names its shader, values and textures:

```json
{
  "abyssMaterial": 2,
  "ids": {
    "color_texture": "6d33cf113bfc4cd183855291b38be3c0",
    "shader": "b612f1ee9f5e49a0b04e2e28e9f37485"
  },
  "shader": "shaders/pulse.wesl",
  "textures": {
    "color_texture": "textures/stone.png"
  },
  "values": {
    "color": [1, 0.55, 0.15, 1],
    "speed": 4
  }
}
```

### From code

Each shader has a key under `Shaders`, named after its file, whether or not it is addressable: `pulse.wesl` is `Shaders.Pulse`. A package's shaders are under its own namespace, such as `Acme.Demo.Shaders.Noise`. `LoadShader` reads the shader right away.

```csharp
ShaderId pulse = context.Assets.LoadShader(Shaders.Pulse);
MaterialId hot = context.Assets.CreateMaterial(pulse);
context.Assets.SetColor(hot, "color", new Vector4(1f, 0.5f, 0.1f, 1f));
context.Assets.SetFloat(hot, "speed", 4f);
context.Commands.SetMaterial(entity, hot);   // the system declares AndSetMaterial
context.Assets.Release(hot);                 // the entity keeps it
```

Use the material like any other, with `SetMaterial`, `SetMesh`, `CopyMaterial` and `Release`. Set its values by name:

| Method | Sets |
| --- | --- |
| `SetFloat(material, name, value)` | An `f32`. |
| `SetInt(material, name, value)` | An `i32` or a `u32`. |
| `SetVector(material, name, value)` | A float vector, from a `Vector4`. |
| `SetColor(material, name, color)` | A linear color, with alpha where it has one. |
| `SetMatrix(material, name, value)` | A `mat4x4<f32>`, from a `Matrix4x4`. |
| `SetTexture(material, name, image)` | A texture. `null` empties it. |

`GetFloat` and `GetVector` read a value back. A name the shader doesn't have, or a value of the wrong kind, is refused. `context.Assets.LayoutOf(shader)` lists what a shader takes.

Each change to a material makes Bevy prepare every entity drawn with it again. For the time or the camera, which change every frame, read Bevy's `globals.time` and `view` in the shader. Both come from `bevy_pbr::render::mesh_view_bindings`.

## Edit a shader while the editor is open

When you save a shader, everything drawn with it updates. Materials keep each value whose name, type and size didn't change, and new values start at their defaults. If the file has errors, it keeps drawing as before and the **Logs** panel shows the error.

## Blending and double-sided

A material running your shader is opaque and drawn from the front until you change it.

- **Transparency** sets how it blends. Set it in the Inspector, as `"alpha_mode"` in the file, or with `context.Assets.SetAlphaMode(material, AlphaKind.Blend)`. See [Transparency](meshes-and-materials.md#transparency). With **Mask**, the shader drops pixels with `discard`.
- **Double Sided** draws back faces too, in shadows as well. Set it in the Inspector, as `"double_sided": true` in the file, or with `context.Assets.SetDoubleSided(material, true)`. A back face keeps its front's normal, so a lit shader flips it, as the Lit Shader does with `pbr_functions::prepare_world_normal(in.world_normal, true, is_front)`.

`AlphaModeOf` and `IsDoubleSided` read them back. A UI material always blends.

### Cut-out shadows

A **Mask** material casts the shadow of its cut-out only if its shader also handles the depth and shadow passes. Bevy runs those passes with `PREPASS_PIPELINE` on. The Lit Shader shows the pattern:

1. Compute the color in a function both passes call.
2. Mark the main fragment `@if(!PREPASS_PIPELINE)`, and `discard` under `@if(MAY_DISCARD)`.
3. Add a fragment marked `@if(PREPASS_PIPELINE && PREPASS_FRAGMENT)` that discards the same pixels.

A shader that never names `PREPASS_PIPELINE`, and any blended material, casts the shadow of the whole mesh.

## Move vertices

A shader can move the mesh's vertices, for waves or grass in the wind. Add `@vertex fn vertex`, taking Bevy's `Vertex` and returning a `VertexOutput`. Unpack the vertex first with `decompress_vertex`. Depth and shadows move too only if the shader also handles `PREPASS_PIPELINE`, writing the prepass `VertexOutput` there.

```wgsl
import bevy_pbr::render::{
    forward_io::{Vertex, VertexOutput, decompress_vertex},
    mesh_functions,
    mesh_view_bindings::globals,
    view_transformations::position_world_to_clip,
};

@vertex
fn vertex(packed: Vertex) -> VertexOutput {
    let vertex = decompress_vertex(packed, packed.instance_index);
    var out: VertexOutput;
    let world_from_local = mesh_functions::get_world_from_local(vertex.instance_index);
    out.world_position = mesh_functions::mesh_position_local_to_world(world_from_local, vec4(vertex.position, 1.0));
    out.world_position.y += 0.05 * sin(2.0 * globals.time + out.world_position.x);
    out.position = position_world_to_clip(out.world_position.xyz);
    out.world_normal = mesh_functions::mesh_normal_local_to_world(vertex.normal, vertex.instance_index);
    @if(VERTEX_UVS_A)
    out.uv = vertex.uv;
    @if(VERTEX_OUTPUT_INSTANCE_INDEX)
    out.instance_index = vertex.instance_index;
    return out;
}
```

UI shaders can't replace the vertex stage.

## The first time something is drawn

The GPU compiles a pipeline the first time it draws something new. This takes tens of milliseconds, for Bevy's shaders and yours.

- On Windows, Linux and Android, it compiles in the background. The new thing appears a frame or two late.
- On macOS and in a browser, the frame waits for it. In a browser, a pipeline can take seconds on the player's first visit.

To compile pipelines during loading, call `Prepare(...)` from a [flow](../scripting/lifecycle.md#flows) with the meshes, materials and prefabs you'll draw. Set up the cameras first, fog and all, since camera settings are part of each pipeline.

## Shaders compiled ahead for a build

A built game doesn't compile your shaders from source. Each set of switches a draw turns on makes a separate program, a **variant**. The editor records every variant of your shaders it draws, in the Scene panel or in Play, and compiles each to SPIR-V in the background. The status bar shows progress, such as *Compiling shaders 2 of 6 · glow.wesl*.

Only your shaders and your packages' shaders have variants. Bevy's own ship with the engine.

### The variant list

The variants are kept in `settings/shader-variants.json`. Commit it with your other settings.

```json
{
  "abyssShaderVariants": 1,
  "shaders": {
    "shaders/glow.wgsl": [
      ["MULTISAMPLED", "VERTEX_COLORS", "VERTEX_UVS"],
      ["VERTEX_COLORS"]
    ]
  }
}
```

A new variant adds a line. If the file can't be read, for example after a bad merge, the editor leaves it alone and logs a message until you fix it.

### The Shader Variants page

**Edit ▸ Project Settings ▸ Shader Variants** lists each shader's variants with their switches and SPIR-V size. Switches every variant shares are folded under **Shared by all**.

- **Copy** makes a new variant from a row, for one the editor never draws. Click a switch to drop it, and again to bring it back. **+ Switch** adds a switch, such as `STRIPED` or `BLUR_TAPS=8`. **Add** saves the copy.
- **×** removes a variant.
- **Clear** removes all variants of one shader.
- **Clear All** empties the list and deletes every compiled variant. It asks first.

A removed variant is recorded again the next time it's drawn. A variant you add by hand shows *not compiled* until the shader is drawn, and a build compiles it either way.

### What a build compiles

A build compiles every variant in the list for its platform. It needs no `cache` folder and no GPU. One list serves every platform:

- **Windows, macOS and Linux**: each variant, plus a version for GPUs without binding arrays where needed.
- **Android and iOS**: the same, plus each one without MSAA.
- **Web**: what WebGPU and WebGL2 need, as WGSL.

Compiled variants keep only their entry point names. The editor compiles a variant again only when its file, a file it imports, or Bevy's shader library changes. See [Build and run your game](../getting-started/build.md).

### The shader's Inspector

Select a shader in the Project panel. Its **Compiled** section shows how many variants were recorded and compiled, their size, and a row for each variant. **Clear** deletes the variants. Errors show here and in the log, with the file, line and column when known. **Text** shows the shader's source.

### Use Compiled Shaders

**Edit ▸ Use Compiled Shaders** draws your shaders the way a built game does, from compiled variants only. A variant nobody compiled draws magenta, and the log shows how it differs from the nearest compiled one. The editor then records and compiles it.

### Before you build

A built game draws a variant that isn't in the list magenta. Before you build, play through your game in the editor with **Use Compiled Shaders** on, so every camera, light and mesh has been drawn with your shaders at least once.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Build and run your game](../getting-started/build.md)
- Scripting API: [ShaderId](../../api/abyss.core.shaderid.md), [ShaderAddress](../../api/abyss.core.shaderaddress.md), [ShaderFiles](../../api/abyss.core.shaderfiles.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ShaderLayout](../../api/abyss.core.shaderlayout.md), [ShaderValue](../../api/abyss.core.shadervalue.md), [AlphaKind](../../api/abyss.core.alphakind.md), [MaterialId](../../api/abyss.core.materialid.md)
