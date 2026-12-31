# Shaders

A shader is a program the GPU runs to draw a surface. Write your own in WESL and draw with them through materials.

## The shaders folder

Your shaders are `.wesl` files in the `shaders` folder, beside `assets` and `scripts`. To make one there, choose **+ ▸ Shader** in the Project panel, then **Lit**, **Unlit**, **UI**, **Text** or **Sprite**. A Lit shader is lit and shadowed by the scene's lights, and an Unlit shader ignores them. A UI shader draws a UI element (see [UI documents](../ui/documents.md)), a Text shader the letters of a UI text (see [A text's shader](#a-texts-shader)), and a Sprite shader a sprite (see [A sprite's shader](#a-sprites-shader)). The new shader's comments explain what the engine reads from it.

Double-click a shader to open it in your code editor. When you save it, everything drawn with it updates. If the file has errors, it keeps drawing as before and the **Logs** panel shows the error. The rest of this page is about shaders for meshes.

## WESL

WESL is WGSL, the WebGPU shading language, with imports and switches added. Plain WGSL is valid WESL, and a `.wgsl` file in the `shaders` folder works the same way.

- **Imports** go at the top, each ending with a semicolon, such as `import bevy_pbr::render::forward_io::VertexOutput;`.
- **A switch**, `@if(NAME)`, keeps the statement or block after it only when `NAME` is on. `@else` follows for when it's off. Bevy turns these on per draw, such as `VERTEX_UVS_A` for a mesh with texture coordinates.

To import another of your shaders, use its path in the `shaders` folder after `package::`. `import package::common::noise::fbm;` takes `fbm` from `common/noise.wesl`. For a package's shader, use the package id with `_` for each `.`, such as `import acme_demo::noise::fbm;`.

### Shaders from before Bevy 0.20

The engine refuses a shader written for the older Bevy composer, and the log says so. Convert each directive:

| Before | In WESL |
| --- | --- |
| `#import bevy_pbr::forward_io::VertexOutput` | `import bevy_pbr::render::forward_io::VertexOutput;` |
| `#import bevy_ui::ui_vertex_output::UiVertexOutput` | `import bevy_ui_render::ui_vertex_output::UiVertexOutput;` |
| `#define_import_path my_game::noise` | Nothing. A file is imported by its path, `package::noise`. |
| `#ifdef NAME` … `#else` … `#endif` | `@if(NAME) { … } @else { … }` |
| `#{MATERIAL_BIND_GROUP}` | `constants::MATERIAL_BIND_GROUP` |

Most of Bevy's library moved under `render`, such as `bevy_pbr::render::pbr_functions`.

## What a shader takes

A mesh shader has a fragment entry point named `fragment` that takes Bevy's `VertexOutput`. The engine reads a material's values from the shader itself:

- **Values** are the fields of the struct at `@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform>`. Each is a 32-bit float or integer, a vector of two to four, or a 4×4 float matrix, up to 256 bytes in all.
- **Textures** are `texture_2d<f32>` at bindings 1, 3, 5 and 7, each with its sampler at the next binding. An empty texture slot samples white.

Attributes before a value say how it starts and how the Inspector shows it:

| Attribute | Description |
| --- | --- |
| `@default(2.0)` | What it starts as, one number for each of its parts: `@default(1.0, 0.5)` for a `vec2<f32>`. Without it, a value starts at 0, and a color white. A color's is in sRGB, as a screen shows it. |
| `@range(0.0, 1.0)` | Shows a single number as a slider between the two ends, with a box to type it in. Code can still set any value. |
| `@color` | Shows a `vec3<f32>` or `vec4<f32>` as a color. |
| `@hdr_color` | Shows it as an HDR color, with an intensity that can go past 1, for glows. |

The engine reads them from the values struct and removes them before the shader is compiled.

```wgsl
import bevy_pbr::render::{forward_io::VertexOutput, mesh_view_bindings::globals};

struct Params {
    @color @default(0.54, 0.7, 0.95, 1.0) color: vec4<f32>,
    @default(2.0) @range(0.0, 10.0) speed: f32,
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

A material running this shader has `color`, `speed` and `color_texture`. For the time or the camera, which change every frame, read Bevy's `globals.time` and `view` from `bevy_pbr::render::mesh_view_bindings` in the shader.

### Tiling and Offset

A Standard material's **Tiling** and **Offset** (see [Meshes and materials](meshes-and-materials.md#standard)) are part of Bevy's own shader. Your shader reads its textures where it decides, so a material running it has Tiling and Offset only if the shader declares them.

The Lit and Unlit shaders start with both, and read their texture where they lay it, as a Standard material does:

```wgsl
struct Params {
    @color color: vec4<f32>,
    @default(1.0, 1.0) tiling: vec2<f32>,
    offset: vec2<f32>,
}

// in the fragment
color *= textureSample(color_texture, color_sampler, in.uv * params.tiling + params.offset);
```

- **To remove them**, delete both fields and read the texture at `in.uv`.
- **To add them** to another shader, such as a UI shader, add both fields and read each texture at `in.uv * params.tiling + params.offset`. Keep `in.uv` for anything about the shape, such as a UI element's fill or corners.

The Inspector shows a row for each. From code, `context.Assets.Set(material, Shaders.Water.Tiling, new Vector2(4f, 2f))` sets them.

### A sprite's shader

A sprite's shader starts from the sprite as it's drawn without one. Its fragment takes the `VertexOutput` of Bevy's 2D meshes, `bevy_sprite_render::mesh2d::vertex_output`, and Bevy's sprite functions give the sprite's color:

- `sample_final_color(in.uv, in.instance_index)` is the sprite as drawn, with its image, Color, Flip and Draw Mode.
- `sample_sprite_texture(in.uv, in.instance_index)` is its image alone, without the Color.

Both are in `bevy_sprite_render::sprite_mesh::functions`. The sprite's own values hold bindings 0 to 2, so a sprite shader's values are the struct at binding 20, and its textures are at 21, 23, 25 and 27, each with its sampler at the next binding. A new Sprite shader has them in place, and ends as Bevy ends a sprite's color: tone mapped where the camera asks for it, and converted to the space the camera blends in.

A sprite drawn with a material blends as sprites do, unless the material's **Transparency** is **Add**, **Multiply** or **Premultiplied**. For **Multiply** and **Premultiplied** the shader returns its color multiplied by its alpha, and Bevy turns on `BLEND_MULTIPLY` or `BLEND_PREMULTIPLIED_ALPHA` to tell it. A new Sprite shader does this already.

### A text's shader

A text's shader draws the letters of a UI text in place of the engine's own drawing. Give the text a material running it in its **Material** (see [Text materials](../ui/rich-text.md#text-materials)). It imports `abyss::text`, and its fragment takes a `TextVertexOutput`:

| Field | Description |
| --- | --- |
| `in.uv` | Where the pixel is in the font's atlas. `glyph(in)` reads the letter there. |
| `in.color` | The letter's color, from the text, its tags and its effects, with the element's opacity. |
| `in.point` | Where the pixel is on the letter, from 0, 0 at its top left to 1, 1 at its bottom right. |
| `in.size` | The letter's size in pixels. |
| `in.index` | The letter's place among the text's letters, from 0. |

`glyph(in)` is the letter as the font draws it: white, as opaque as the letter covers the pixel, or a color font's own colors. `globals.time` from `abyss::text` is the seconds the game has run, starting again from 0 each hour. Values and textures are where a UI shader's are.

```wgsl
import abyss::text::{TextVertexOutput, glyph, globals};

struct Params {
    @color top: vec4<f32>,
    @color bottom: vec4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: TextVertexOutput) -> @location(0) vec4<f32> {
    let color = mix(params.top, params.bottom, in.point.y);
    return vec4<f32>(color.rgb, color.a * glyph(in).a * in.color.a);
}
```

The shader returns a color that isn't premultiplied, as a UI shader does. A text's shadow is still drawn by the engine.

## Materials that run a shader

### In the editor

1. In the Project panel, choose **Material** from the **+** menu.
2. In the Inspector, pick your shader in the **Shader** list.
3. Set the values and textures.

The **Shader** list names each shader after its file, so `pulse_glow.wesl` is **Pulse Glow**. A shader in a folder is in that folder's submenu, such as **Effects ▸ Pulse Glow**, and a package's shaders are under the package's name. Type to search by name or folder, and press Enter to pick the first match.

Give the material to entities like any material (see [Meshes and materials](meshes-and-materials.md)), or a sprite's material to a sprite (see [Sprite materials](../2d/sprites.md#sprite-materials)).

### From code

Each shader has a key under `Shaders`, named after its file, whether or not it is addressable. `pulse.wesl` is `Shaders.Pulse`. The build reads what the shader takes, so the key also has a key for each value and texture, named after it: `glow_color` is `Shaders.Pulse.GlowColor`.

```csharp
ShaderId pulse = context.Assets.LoadShader(Shaders.Pulse);
MaterialId hot = context.Assets.CreateMaterial(pulse);
context.Assets.Set(hot, Shaders.Pulse.Color, new Color(1f, 0.5f, 0.1f));
context.Assets.Set(hot, Shaders.Pulse.Speed, 4f);
context.Assets.SetTexture(hot, Shaders.Pulse.ColorTexture, image);   // null empties the slot
context.Commands.SetMaterial(entity, hot);   // the system declares AndSetMaterial
context.Assets.Release(hot);                 // the entity keeps it
```

Each value's key is typed by what it holds, so a value the shader doesn't take, or one of the wrong type, doesn't compile. The keys update as you save the shader.

| Shader type | C# type |
| --- | --- |
| `f32`, `i32`, `u32` | `float`, `int`, `uint` |
| `vec2<f32>`, `vec3<f32>`, `vec4<f32>` | `Vector2`, `Vector3`, `Vector4`, or `Color` for a `@color` or `@hdr_color` |
| `mat4x4<f32>` | `Matrix4x4` |

`context.Assets.Get(material, key)` reads a value back. Setting a value makes no garbage, so a system can set one every frame.

A value changes the material for everything drawn with it. To change one entity's alone, give it its own copy first with `context.Assets.CopyMaterial(material)`. When you press **Stop** in the editor, every material is put back as it was when you pressed **Play**: a material file is read again, keeping what you changed in the Inspector while the game played.

The Standard material has keys too, under `Shaders.Standard`: `Color`, `Emissive`, `Metallic`, `Roughness`, `Reflectance`, `AlphaCutoff`, `Tiling` and `Offset`, such as `context.Assets.Set(material, Shaders.Standard.Metallic, 1f)`. A tween moves any of these values, a shader's or the Standard material's (see [Tweens](../animation/tweens.md#materials)).

A vector of integers, such as `vec2<i32>`, has no key. Set it by name with `world.SetWords`. The other by-name calls, `SetFloat`, `SetInt`, `SetVector`, `SetColor`, `SetMatrix` and `SetTexture`, are for a shader chosen while the game runs, and `context.Assets.LayoutOf(shader)` lists what it takes. A quoted name that matches a value or texture of one of your shaders is a build warning (ABYSS072) that names the key to use.

## Blending and double-sided

- **Transparency** sets how it blends, opaque by default (see [Transparency](meshes-and-materials.md#transparency)). Set it in the Inspector, or with `context.Assets.SetAlphaMode(material, AlphaKind.Blend)`. With **Mask**, the shader drops pixels with `discard`.
- **Double Sided** draws back faces too. Set it in the Inspector, or with `context.Assets.SetDoubleSided(material, true)`. A back face keeps its front's normal, so a lit shader flips it, as a new Lit shader does with `pbr_functions::prepare_world_normal(in.world_normal, true, is_front)`.

### Cut-out shadows

A **Mask** material casts the shadow of its cut-out only if its shader also handles the depth and shadow passes, which Bevy runs with `PREPASS_PIPELINE` on. A new Lit shader shows the pattern:

1. Compute the color in a function both passes call.
2. Mark the main fragment `@if(!PREPASS_PIPELINE)`, and `discard` under `@if(MAY_DISCARD)`.
3. Add a fragment marked `@if(PREPASS_PIPELINE && PREPASS_FRAGMENT)` that discards the same pixels.

## Move vertices

A shader can move the mesh's vertices, for waves or grass in the wind. Add `@vertex fn vertex`, taking Bevy's `Vertex` and returning a `VertexOutput`. Unpack the vertex first with `decompress_vertex`. Depth and shadows move too only if the shader also handles `PREPASS_PIPELINE`. UI shaders can't replace the vertex stage.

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

## The first time something is drawn

The GPU compiles a pipeline the first time it draws something new. On Windows, Linux and Android, it compiles in the background and the new thing appears a frame or two late. On macOS and in a browser, the frame waits for it.

To compile pipelines during loading, call `Prepare(...)` from a [flow](../scripting/lifecycle.md#flows) with the meshes, materials and prefabs you'll draw. Set up the cameras first.

## Shaders compiled ahead for a build

A built game doesn't compile your shaders from source. Each set of switches a draw turns on makes a separate program, a **variant**. The editor records every variant of your shaders it draws, in the Scene panel or in Play, and compiles each to SPIR-V in the background. A build compiles every variant in the list for its platform. Bevy's own shaders ship with the engine.

The variants are kept in `settings/shader-variants.json`. Commit it with your other settings.

### The Shader Variants page

**Edit ▸ Project Settings ▸ Shader Variants** lists each shader's variants with their switches. To add a variant the editor never draws:

1. Click **Copy** on a row.
2. Click a switch to drop it, or **+ Switch** to add one, such as `BLUR_TAPS=8`.
3. Click **Add**.

A variant you remove is recorded again the next time it's drawn.

### Before you build

A built game draws a variant that isn't in the list magenta. To check that every variant is there:

1. Choose **Edit ▸ Use Compiled Shaders**. The editor then draws your shaders from compiled variants only, as a built game does.
2. Play through your game, so every camera, light and mesh has been drawn with your shaders at least once. A missing variant draws magenta, and the editor then compiles it.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Build and run your game](../getting-started/build.md)
- Scripting API: [ShaderId](../../api/abyss.core.shaderid.md), [ShaderAddress](../../api/abyss.core.shaderaddress.md), [ShaderFiles](../../api/abyss.core.shaderfiles.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ShaderLayout](../../api/abyss.core.shaderlayout.md), [ShaderValue](../../api/abyss.core.shadervalue.md), [AlphaKind](../../api/abyss.core.alphakind.md), [MaterialId](../../api/abyss.core.materialid.md)
