namespace Abyss.Editor.ViewModels;

/// <summary>What the Project panel's Shader > Lit, Unlit, UI and Sprite make: a WESL file to start from.</summary>
/// <remarks>
/// Each draws as it is the moment it is made - a material running it is white, textured where it is
/// given a texture, and a sprite's draws the sprite as it is without one - and says, in its
/// comments, what the engine reads out of it: the values at binding 0 (20 for a sprite's), which a
/// script sets by name, what each starts as, and the texture slots. Written in
/// WESL, as Bevy 0.20's own shaders are: its imports first, and what is kept only where a switch is
/// on marked <c>@if</c>.
/// </remarks>
public static class ShaderTemplates
{
    /// <summary>A surface lit by the scene's lights, the way Bevy's own surfaces are.</summary>
    public const string Lit =
        """
        // A lit shader: drawn lit by the scene's lights, the way Bevy's own surfaces are.
        //
        // What a material running it holds is the struct at binding 0. The engine reads the names
        // from here, and a script sets each by the key the build writes for it from this file:
        // world.Set(material, Shaders.<file>.Color, ...).
        // @default says what a value starts as, @range the two ends of its slider, and @color that
        // it is a color. Textures go at bindings 1, 3, 5 and 7, each with its sampler after it; one
        // nothing is given to samples white.
        //
        // A material whose Transparency is Mask leaves out every pixel less opaque than its cutoff,
        // and its shadow and depth too: they are drawn with this shader as well, PREPASS_PIPELINE
        // on, by the fragments at the end. Blend, Add and the rest draw it over what is behind.
        @if(PREPASS_PIPELINE)
        import bevy_pbr::prepass::io::{VertexOutput, FragmentOutput};
        @else
        import bevy_pbr::render::{
            forward_io::{VertexOutput, FragmentOutput},
            mesh_bindings::mesh,
            mesh_view_bindings::view,
            pbr_functions,
            pbr_types,
        };

        struct Params {
            @color color: vec4<f32>,
            @default(0.5) @range(0.0, 1.0) roughness: f32,
            @range(0.0, 1.0) metallic: f32,
            @default(0.5) @range(0.0, 1.0) cutoff: f32,
            @default(1.0, 1.0) tiling: vec2<f32>,
            offset: vec2<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var color_texture: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var color_sampler: sampler;

        // Its color where a pixel is, texture and all: the texture repeated tiling times along U
        // and V and moved by offset, as a Standard material lays its textures. Without the two
        // values, read it at in.uv.
        fn surface_color(in: VertexOutput) -> vec4<f32> {
            var color = params.color;
            @if(VERTEX_UVS_A)
            color *= textureSample(color_texture, color_sampler, in.uv * params.tiling + params.offset);
            return color;
        }

        @if(!PREPASS_PIPELINE)
        @fragment
        fn fragment(in: VertexOutput, @builtin(front_facing) is_front: bool) -> FragmentOutput {
            let color = surface_color(in);
            @if(MAY_DISCARD)
            if color.a < params.cutoff {
                discard;
            }

            var surface = pbr_types::pbr_input_new();
            // Shadowed and fogged as Bevy's own surfaces are, which a new input is not: the mesh's
            // flags say whether it receives shadows.
            @if(VERTEX_OUTPUT_INSTANCE_INDEX)
            surface.flags = mesh[in.instance_index].flags;
            surface.material.flags |= pbr_types::STANDARD_MATERIAL_FLAGS_FOG_ENABLED_BIT;
            surface.material.base_color = color;
            surface.material.perceptual_roughness = params.roughness;
            surface.material.metallic = params.metallic;
            surface.frag_coord = in.position;
            surface.world_position = in.world_position;
            // Turned round on a back face, which only a Double Sided material draws.
            surface.world_normal = pbr_functions::prepare_world_normal(in.world_normal, true, is_front);
            surface.N = normalize(surface.world_normal);
            surface.is_orthographic = view.clip_from_view[3].w == 1.0;
            surface.V = pbr_functions::calculate_view(in.world_position, surface.is_orthographic);

            var out: FragmentOutput;
            out.color = pbr_functions::apply_pbr_lighting(surface);
            out.color = pbr_functions::main_pass_post_lighting_processing(surface, out.color);
            return out;
        }

        // A cut-out material's shadow and depth: the pixels the surface leaves out left out here too.
        @if(PREPASS_PIPELINE && PREPASS_FRAGMENT)
        @fragment
        fn fragment(in: VertexOutput) -> FragmentOutput {
            if surface_color(in).a < params.cutoff {
                discard;
            }

            var out: FragmentOutput;
            @if(NORMAL_PREPASS)
            out.normal = vec4(in.world_normal * 0.5 + vec3(0.5), 1.0);
            @if(UNCLIPPED_DEPTH_ORTHO_EMULATION)
            out.frag_depth = in.unclipped_depth;
            return out;
        }

        @if(PREPASS_PIPELINE && !PREPASS_FRAGMENT)
        @fragment
        fn fragment(in: VertexOutput) {
            if surface_color(in).a < params.cutoff {
                discard;
            }
        }

        """;

    /// <summary>
    /// A UI element drawn with a material: its color and image, filled from its left as far as a
    /// value says, and kept inside its rounded corners, which Bevy leaves to the shader.
    /// </summary>
    public const string Ui =
        """
        // A UI shader: draws a UI element with a material, above its background and image and below
        // its text. Given to an element by a material file running it, in the element's Material.
        //
        // What a material running it holds is the struct at binding 0. The engine reads the names
        // from here, and a script sets each by the key the build writes for it from this file:
        // world.Set(material, Shaders.<file>.Fill, ...).
        // @default says what a value starts as, @range the two ends of its slider, and @color that
        // it is a color. Textures go at bindings 1, 3, 5 and 7, each with its sampler after it; one
        // nothing is given to samples white.
        //
        // in.uv runs from 0, 0 at the element's top left to 1, 1 at its bottom right; in.size is its
        // size in pixels; in.border_radius_x and in.border_radius_y its corners' radii across and
        // down, top left, top right, bottom right and bottom left, in pixels.
        import bevy_ui_render::ui_vertex_output::UiVertexOutput;

        struct Params {
            @color color: vec4<f32>,
            @default(1.0) @range(0.0, 1.0) fill: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var color_texture: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var color_sampler: sampler;

        // How far outside the element a pixel is, its corners rounded as the element's are: below
        // zero inside.
        fn outside(in: UiVertexOutput) -> f32 {
            let point = (in.uv - 0.5) * in.size;
            let right = point.x > 0.0;
            let below = point.y > 0.0;
            let top = vec2<f32>(
                select(in.border_radius_x.x, in.border_radius_x.y, right),
                select(in.border_radius_y.x, in.border_radius_y.y, right),
            );
            let bottom = vec2<f32>(
                select(in.border_radius_x.w, in.border_radius_x.z, right),
                select(in.border_radius_y.w, in.border_radius_y.z, right),
            );
            let radius = select(top, bottom, below);
            // From the middle of the nearest corner's curve: in the curve where past it both ways.
            let corner = abs(point) - 0.5 * in.size + radius;
            if corner.x <= 0.0 || corner.y <= 0.0 || min(radius.x, radius.y) <= 0.0 {
                return max(corner.x - radius.x, corner.y - radius.y);
            }
            return (length(corner / radius) - 1.0) * min(radius.x, radius.y);
        }

        @fragment
        fn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {
            var color = params.color * textureSample(color_texture, color_sampler, in.uv);

            // Filled from the left as far as `fill` says: a bar at 0.5 is half full.
            if in.uv.x > params.fill {
                color.a = 0.0;
            }

            color.a *= clamp(0.5 - outside(in), 0.0, 1.0);
            return color;
        }

        """;

    /// <summary>
    /// A sprite drawn with a material: as Bevy draws it, tinted, and turned toward a flash color as
    /// far as a value says, for a hit; finished as Bevy finishes a sprite's color.
    /// </summary>
    public const string Sprite =
        """
        // A sprite shader: draws a sprite with a material, starting from the sprite as it is drawn
        // without one - its image, color, flip and Draw Mode. Given to a sprite by a material file
        // running it, in the sprite's Material.
        //
        // What a material running it holds is the struct at binding 20, past the sprite's own. The
        // engine reads the names from here, and a script sets each by the key the build writes for it:
        // world.Set(material, Shaders.<file>.Flash, ...). @default says what a value starts
        // as, @range the two ends of its slider, and @color that it is a color. Textures go at
        // bindings 21, 23, 25 and 27, each with its sampler after it; one nothing is given to samples
        // white.
        //
        // sample_final_color gives the sprite's color at in.uv, which runs from 0, 0 at its top left
        // to 1, 1 at its bottom right; sample_sprite_texture its image's alone, untinted.
        import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;
        import bevy_sprite_render::mesh2d::view_bindings::view;
        import bevy_sprite_render::sprite_mesh::functions::sample_final_color;
        @if(TONEMAP_IN_SHADER)
        import bevy_core_pipeline::tonemapping;
        @if(SRGB_OUTPUT)
        import bevy_render::color_operations::linear_to_srgb;
        @if(OKLAB_OUTPUT)
        import bevy_render::color_operations::linear_rgb_to_oklab;

        struct Params {
            @color color: vec4<f32>,
            @color flash_color: vec4<f32>,
            @range(0.0, 1.0) flash: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(20) var<uniform> params: Params;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            var color = params.color * sample_final_color(in.uv, in.instance_index);

            // Toward flash_color as far as flash says, keeping the sprite's shape: at 1, a
            // silhouette of that color.
            color = vec4<f32>(mix(color.rgb, params.flash_color.rgb, params.flash), color.a);

            // As Bevy finishes a sprite's color: tone mapped where the camera has it done here, and
            // in the space the camera blends in.
            @if(TONEMAP_IN_SHADER)
            color = tonemapping::tone_mapping(color, view.color_grading);
            @if(SRGB_OUTPUT)
            color = vec4<f32>(linear_to_srgb(color.rgb), color.a);
            @if(OKLAB_OUTPUT)
            color = vec4<f32>(linear_rgb_to_oklab(color.rgb), color.a);

            // A material blending Premultiplied or Multiply blends a color multiplied by its alpha.
            @if(BLEND_PREMULTIPLIED_ALPHA)
            color = vec4<f32>(color.rgb * color.a, color.a);
            @if(BLEND_MULTIPLY)
            color = vec4<f32>(color.rgb * color.a, color.a);
            return color;
        }

        """;

    /// <summary>A surface drawn its color as it is, whatever the lights are.</summary>
    public const string Unlit =
        """
        // An unlit shader: drawn its color as it is, whatever the scene's lights are.
        //
        // What a material running it holds is the struct at binding 0. The engine reads the names
        // from here, and a script sets each by the key the build writes for it from this file:
        // world.Set(material, Shaders.<file>.Color, ...).
        // @default says what a value starts as, @range the two ends of its slider, and @color that
        // it is a color. Textures go at bindings 1, 3, 5 and 7, each with its sampler after it; one
        // nothing is given to samples white.
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            @color color: vec4<f32>,
            @default(1.0, 1.0) tiling: vec2<f32>,
            offset: vec2<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var color_texture: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var color_sampler: sampler;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            var color = params.color;
            // The texture repeated tiling times along U and V and moved by offset, as a Standard
            // material lays its textures. Without the two values, read it at in.uv.
            @if(VERTEX_UVS_A)
            color *= textureSample(color_texture, color_sampler, in.uv * params.tiling + params.offset);
            return color;
        }

        """;

    /// <summary>
    /// A UI text's letters drawn with a material: from one color at their tops to another at their
    /// feet, with a shine sweeping across them a letter after another.
    /// </summary>
    public const string Text =
        """
        // A text shader: draws the letters of a UI text, in place of the engine's own drawing. Given
        // to a text by a material file running it, in the text's Material. Its tags, effects and
        // typewriter still move, color and fade each letter before it is drawn here.
        //
        // What a material running it holds is the struct at binding 0. The engine reads the names
        // from here, and a script sets each by the key the build writes for it from this file:
        // world.Set(material, Shaders.<file>.Top, ...).
        // @default says what a value starts as, @range the two ends of its slider, and @color that
        // it is a color. Textures go at bindings 1, 3, 5 and 7, each with its sampler after it; one
        // nothing is given to samples white.
        //
        // glyph(in) is the letter as the font draws it: white, as opaque as the letter covers the
        // pixel. in.color is its color, from the text, its tags and its effects; in.point runs from
        // 0, 0 at its top left to 1, 1 at its bottom right; in.size is its size in pixels; in.index
        // its place among the text's letters, from 0; and globals.time the seconds the game has run.
        import abyss::text::{TextVertexOutput, glyph, globals};

        struct Params {
            @color @default(1.0, 0.964, 0.767, 1.0) top: vec4<f32>,
            @color @default(0.931, 0.701, 0.248, 1.0) bottom: vec4<f32>,
            @default(0.5) @range(0.0, 4.0) shine_speed: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment(in: TextVertexOutput) -> @location(0) vec4<f32> {
            // From the top of each letter to its foot, one color into the other, in the text's color.
            var color = mix(params.top, params.bottom, in.point.y) * in.color;

            // A shine sweeping across the text, a letter after another.
            let sweep = fract(globals.time * params.shine_speed - f32(in.index) * 0.06) * 3.0 - 1.0;
            let shine = smoothstep(0.25, 0.0, abs(in.point.x + in.point.y * 0.4 - sweep));
            color = vec4<f32>(mix(color.rgb, vec3<f32>(1.0), shine * 0.85), color.a);

            // As opaque as the letter covers the pixel.
            color.a *= glyph(in).a;
            return color;
        }

        """;
}

/// <summary>Which of <see cref="ShaderTemplates"/> a shader made from the Project panel starts as.</summary>
public enum ShaderTemplate
{
    /// <summary>A surface lit by the scene's lights.</summary>
    Lit,

    /// <summary>A surface drawn its color as it is.</summary>
    Unlit,

    /// <summary>A UI element drawn with a material.</summary>
    Ui,

    /// <summary>A sprite drawn with a material.</summary>
    Sprite,

    /// <summary>A UI text's letters drawn with a material.</summary>
    Text,
}
