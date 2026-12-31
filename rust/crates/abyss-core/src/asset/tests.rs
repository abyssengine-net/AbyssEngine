use super::*;
use bevy_mesh::VertexAttributeValues;

const TRIANGLE: [[f32; 3]; 3] = [[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [0.0, 1.0, 0.0]];

fn data(indices: &[u32]) -> MeshData<'_> {
    MeshData { positions: &TRIANGLE, normals: None, uvs: None, colors: None, indices }
}

#[test]
fn a_well_formed_triangle_is_accepted() {
    assert!(data(&[0, 1, 2]).validate().is_ok());
}

#[test]
fn a_mesh_with_no_vertices_is_rejected() {
    let empty = MeshData { positions: &[], normals: None, uvs: None, colors: None, indices: &[] };

    assert!(matches!(empty.validate(), Err(AbyssError::InvalidMesh(_))));
}

/// The check that stops a GPU-side out-of-bounds read, which has no error attached to it.
#[test]
fn an_index_past_the_end_is_rejected_with_the_number_in_it() {
    let Err(AbyssError::InvalidMesh(message)) = data(&[0, 1, 7]).validate() else {
        panic!("an index past the end must be rejected");
    };

    assert!(message.contains('7'), "the message has to name the index: {message}");
}

#[test]
fn a_part_triangle_is_rejected() {
    assert!(matches!(data(&[0, 1]).validate(), Err(AbyssError::InvalidMesh(_))));
}

#[test]
fn an_attribute_of_the_wrong_length_is_rejected() {
    let normals = [[0.0, 0.0, 1.0]];
    let mismatched = MeshData {
        positions: &TRIANGLE,
        normals: Some(&normals),
        uvs: None,
        colors: None,
        indices: &[0, 1, 2],
    };

    assert!(matches!(mismatched.validate(), Err(AbyssError::InvalidMesh(_))));
}

/// A mesh's colors become Bevy's color attribute, as given: in floats, or in four bytes each, red
/// first in memory; a count that is not the vertices' is refused, saying so.
#[test]
fn a_mesh_carries_its_colors_as_floats_or_bytes() {
    let floats = [[1.0, 0.5, 0.25, 1.0], [0.0, 0.0, 0.0, 0.5], [0.2, 0.4, 0.6, 0.8]];
    let mesh = MeshData { colors: Some(MeshColors::Floats(&floats)), ..data(&[0, 1, 2]) };
    assert!(mesh.validate().is_ok());
    let Some(VertexAttributeValues::Float32x4(made)) =
        mesh.build().attribute(Mesh::ATTRIBUTE_COLOR).cloned()
    else {
        panic!("the colors are the mesh's color attribute");
    };
    assert_eq!(made, floats);

    let packed = [0xFF00_FF80_u32, 0x0000_0000, 0x8040_20FF];
    let mesh = MeshData { colors: Some(MeshColors::Packed(&packed)), ..data(&[0, 1, 2]) };
    let Some(VertexAttributeValues::Unorm8x4(made)) =
        mesh.build().attribute(Mesh::ATTRIBUTE_COLOR).cloned()
    else {
        panic!("the bytes are the mesh's color attribute, still bytes");
    };
    assert_eq!(made[0], [128, 255, 0, 255], "red is the first byte in memory");
    assert_eq!(made[1], [0; 4]);
    assert_eq!(made[2], [255, 32, 64, 128]);

    let short = MeshData { colors: Some(MeshColors::Packed(&packed[..2])), ..data(&[0, 1, 2]) };
    let Err(AbyssError::InvalidMesh(message)) = short.validate() else {
        panic!("two colors for three vertices must be refused");
    };
    assert_eq!(message, "2 colors for 3 vertices");

    assert!(
        data(&[0, 1, 2]).build().attribute(Mesh::ATTRIBUTE_COLOR).is_none(),
        "none given, none made"
    );
}

/// The default material is Bevy's, not zeroed - a zeroed one is black and invisible.
#[test]
fn the_default_material_is_white_and_not_transparent() {
    let spec = MaterialSpec::default();

    assert_eq!(spec.base_color, [1.0, 1.0, 1.0, 1.0]);
    assert_eq!(spec.emissive, [0.0, 0.0, 0.0, 1.0], "a surface does not glow by default");
    assert!(!spec.unlit);
    assert!(!spec.double_sided);
    assert_eq!(spec.reflectance, 0.5, "Bevy's own default, which is about four per cent");
    assert_eq!(spec.alpha_mode, AlphaKind::Opaque as u32);

    // Every slot empty, and named one at a time rather than in a loop: a slot silently left
    // out of the default would be a texture nobody could clear.
    assert_eq!(spec.base_color_texture, NO_ASSET, "a material has no texture by default");
    assert_eq!(spec.emissive_texture, NO_ASSET);
    assert_eq!(spec.metallic_roughness_texture, NO_ASSET);
    assert_eq!(spec.normal_map_texture, NO_ASSET);
    assert_eq!(spec.occlusion_texture, NO_ASSET);
}

/// An alpha mode this build does not name is refused rather than drawn as something else.
#[test]
fn an_alpha_mode_the_engine_does_not_name_is_refused() {
    assert_eq!(AlphaKind::from_u32(0).unwrap(), AlphaKind::Opaque);
    assert_eq!(AlphaKind::from_u32(6).unwrap(), AlphaKind::Multiply);
    assert!(matches!(AlphaKind::from_u32(7), Err(AbyssError::InvalidMaterial(_))));

    let spec = MaterialSpec { alpha_mode: 99, ..Default::default() };

    assert!(matches!(spec.build(MaterialTextures::default()), Err(AbyssError::InvalidMaterial(_))));
}

/// A file a model names beside it is found as the model's prefab finds it: relative to the
/// model's folder, either separator, `..` going up, and none above the asset root.
#[test]
fn a_file_beside_a_model_is_found_relative_to_it() {
    assert_eq!(beside("models/fox/fox.gltf", "fox.png").as_deref(), Some("models/fox/fox.png"));
    assert_eq!(
        beside(r"models\fox\fox.gltf", r"./maps\fox.png").as_deref(),
        Some("models/fox/maps/fox.png")
    );
    assert_eq!(
        beside("models/fox/fox.gltf", "../../textures/a.png").as_deref(),
        Some("textures/a.png")
    );
    assert_eq!(beside("fox.gltf", "a.png").as_deref(), Some("a.png"));
    assert_eq!(beside("models/fox.gltf", "../../a.png"), None);
    assert_eq!(beside("models/fox.gltf", ".."), None);

    // In a package, in the model's package; never out of it.
    assert_eq!(
        beside("acme.demo://models/fox/fox.gltf", "../textures/a.png").as_deref(),
        Some("acme.demo://models/textures/a.png")
    );
    assert_eq!(beside("acme.demo://fox.gltf", "../a.png"), None);
}

/// A double-sided surface stops culling, which is one idea and two fields upstream.
///
/// Setting only `double_sided` lights the back faces as though they faced the other way and
/// then culls them anyway, so the flag would appear to do nothing.
#[test]
fn a_double_sided_material_culls_nothing() {
    let spec = MaterialSpec { double_sided: true, ..Default::default() };

    let built = spec.build(MaterialTextures::default()).unwrap().base;

    assert!(built.double_sided);
    assert!(built.cull_mode.is_none());
    assert_eq!(
        MaterialSpec::default().build(MaterialTextures::default()).unwrap().base.cull_mode,
        Some(Face::Back),
    );
}

/// A spec's material is tinted by a mesh's vertex colors only where it asks; one that says
/// nothing does not ask.
#[test]
fn a_spec_asks_for_vertex_colors_or_not() {
    let asks = MaterialSpec { vertex_colors: true, ..Default::default() };

    assert!(asks.build(MaterialTextures::default()).unwrap().extension.vertex_colors);
    assert!(
        !MaterialSpec::default()
            .build(MaterialTextures::default())
            .unwrap()
            .extension
            .vertex_colors
    );
}

/// A tiling and an offset are where a texture is read: a UV times the tiling, plus the
/// offset; Bevy's own default lays each texture once, where the mesh's UVs put it.
#[test]
fn a_tiling_and_an_offset_move_where_a_texture_is_read() {
    let spec = MaterialSpec { tiling: [4.0, 2.0], offset: [0.5, 0.25], ..Default::default() };

    let built = spec.build(MaterialTextures::default()).unwrap().base;

    let read = |u: f32, v: f32| built.uv_transform.transform_point2(Vec2::new(u, v));
    assert_eq!(read(0.0, 0.0), Vec2::new(0.5, 0.25));
    assert_eq!(read(1.0, 1.0), Vec2::new(4.5, 2.25));
    assert_eq!(
        MaterialSpec::default().build(MaterialTextures::default()).unwrap().base.uv_transform,
        StandardMaterial::default().uv_transform,
    );
}

/// Each texture slot is laid by the UV set its bit says, in the slots' order; none said is
/// Bevy's own default, the first for every one.
#[test]
fn each_texture_is_laid_by_the_uv_set_it_says() {
    let built = MaterialSpec { uv1_textures: 0b10010, ..Default::default() }
        .build(MaterialTextures::default())
        .unwrap()
        .base;

    assert_eq!(
        [
            built.base_color_channel,
            built.emissive_channel,
            built.metallic_roughness_channel,
            built.normal_map_channel,
            built.occlusion_channel,
        ],
        [UvChannel::Uv0, UvChannel::Uv1, UvChannel::Uv0, UvChannel::Uv0, UvChannel::Uv1]
    );
    let plain = MaterialSpec::default().build(MaterialTextures::default()).unwrap().base;
    assert_eq!(plain.occlusion_channel, StandardMaterial::default().occlusion_channel);
}

/// A path leaving the asset root is refused, whichever separator it is written with.
///
/// The root is the only boundary between a load and the disk, and a game that loads a path a
/// player typed - a mod name, a save slot, a level from a server - would otherwise be handing
/// out the filesystem.
#[test]
fn a_path_that_leaves_the_root_is_refused() {
    for escape in ["../secrets", "textures/../../secrets", r"..\secrets", "a/../../b"] {
        assert!(
            matches!(validate_path(escape), Err(AbyssError::InvalidAssetPath(_))),
            "`{escape}` must be refused",
        );
    }
}

/// An absolute path is refused too, on both spellings of absolute.
#[test]
fn an_absolute_path_is_refused() {
    for absolute in ["/etc/passwd", r"C:\Windows\system32", r"\\server\share"] {
        assert!(
            matches!(validate_path(absolute), Err(AbyssError::InvalidAssetPath(_))),
            "`{absolute}` must be refused",
        );
    }
}

/// An ordinary path is accepted, including one with dots that are not `..`.
#[test]
fn an_ordinary_path_is_accepted() {
    assert!(validate_path("textures/checker.png").is_ok());
    assert!(validate_path("a.b/c..d/e.png").is_ok(), "`..` inside a name is not a traversal");
    assert!(matches!(validate_path(""), Err(AbyssError::InvalidAssetPath(_))));
}

/// A path in a package is checked as the game's are after its id, which must be one: it may
/// not leave the package, be absolute or empty, or name a package inside it.
#[test]
fn a_package_s_path_is_checked_after_its_id() {
    assert!(validate_path("acme.demo://textures/checker.png").is_ok());
    for refused in [
        "acme.demo://../secrets",
        "acme.demo:///etc/passwd",
        "acme.demo://",
        "Acme://textures/a.png",
        "acme://textures/a.png",
        "acme.demo://acme.other://a.png",
    ] {
        assert!(
            matches!(validate_path(refused), Err(AbyssError::InvalidAssetPath(_))),
            "`{refused}` must be refused",
        );
    }
}

/// An id says what kind of asset it is, and no kind is zero.
///
/// Every kind numbers from zero, so without the kind in the id a caller holding a number could
/// pass a mesh where a texture goes and have it quietly work - and zero, an empty slot, would
/// name the first mesh anybody made.
#[test]
fn an_id_says_its_kind_and_zero_names_nothing() {
    assert_eq!(AssetKind::of(AssetKind::Mesh.first()), Some(AssetKind::Mesh));
    assert_eq!(AssetKind::of(AssetKind::Material.first() + 3), Some(AssetKind::Material));
    assert_eq!(AssetKind::of(AssetKind::Image.first() + 7), Some(AssetKind::Image));
    assert_eq!(AssetKind::of(NO_ASSET), None, "an empty slot is no kind of asset");
    assert_eq!(AssetKind::of(u64::MAX), None);

    assert_eq!(named(AssetKind::Material.first() + 3), "material 3");
}

/// A spec is the size the other side of the boundary believes it is, its fields where it
/// believes they are.
///
/// A hundred and twenty bytes, aligned to eight: two colors, four scalars, a tiling and an offset
/// in sixty-four bytes, four one-byte switches, the transparency rule, five 64-bit texture ids
/// from an eight-byte boundary, then the UV1 textures and four bytes of padding. C# asserts the
/// same numbers against its `Sequential` mirror, so a field added, moved or resized on one side
/// and not the other is a failing test rather than a material read out of the wrong bytes - which
/// is the failure this struct would otherwise have, since it crosses by pointer and nothing checks
/// it per call.
#[test]
fn a_material_spec_is_the_size_the_abi_names() {
    use core::mem::offset_of;

    assert_eq!(core::mem::size_of::<MaterialSpec>(), 120);
    assert_eq!(core::mem::align_of::<MaterialSpec>(), 8);
    assert_eq!(
        [
            offset_of!(MaterialSpec, unlit),
            offset_of!(MaterialSpec, double_sided),
            offset_of!(MaterialSpec, flip_normal_map_y),
            offset_of!(MaterialSpec, vertex_colors),
            offset_of!(MaterialSpec, alpha_mode),
            offset_of!(MaterialSpec, base_color_texture),
            offset_of!(MaterialSpec, uv1_textures),
        ],
        [64, 65, 66, 67, 68, 72, 112]
    );
}

/// Pixels are refused before they reach the GPU unless they are a whole image.
#[test]
fn pixels_that_are_not_a_whole_image_are_refused() {
    let four = [255u8; 2 * 2 * 4];

    assert!(image_from_pixels(2, 2, &four, ImageColor::Srgb).is_ok());

    for (width, height, pixels) in
        [(0, 2, &four[..]), (2, 0, &four[..]), (2, 3, &four[..]), (2, 2, &four[..15])]
    {
        assert!(
            matches!(
                image_from_pixels(width, height, pixels, ImageColor::Srgb),
                Err(AbyssError::InvalidImage(_))
            ),
            "{width} by {height} from {} bytes must be refused",
            pixels.len(),
        );
    }

    // A whole image of the size asked for, refused only because a side is too long: either.
    let long = vec![0u8; (LARGEST_IMAGE as usize + 1) * 4];
    for (width, height) in [(LARGEST_IMAGE + 1, 1), (1, LARGEST_IMAGE + 1)] {
        assert!(
            matches!(
                image_from_pixels(width, height, &long, ImageColor::Srgb),
                Err(AbyssError::InvalidImage(_))
            ),
            "{width} by {height} must be refused"
        );
    }

    assert!(image_from_pixels(LARGEST_IMAGE, 1, &long[4..], ImageColor::Srgb).is_ok());
}

/// The color rule decides the format, which is what decides whether the GPU bends the numbers.
#[test]
fn pixels_are_srgb_or_linear_as_asked() {
    let one = [10u8, 20, 30, 255];

    let seen = image_from_pixels(1, 1, &one, ImageColor::Srgb).unwrap();
    let data = image_from_pixels(1, 1, &one, ImageColor::Linear).unwrap();

    assert_eq!(seen.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
    assert_eq!(data.texture_descriptor.format, TextureFormat::Rgba8Unorm);
    assert_eq!(seen.data.as_deref(), Some(&one[..]), "the bytes are kept as they were given");

    assert_eq!(ImageColor::from_u32(1).unwrap(), ImageColor::Linear);
    assert!(matches!(ImageColor::from_u32(2), Err(AbyssError::InvalidImage(_))));
}

/// A mesh's geometry is its corners and its triangles: as its indices say, or every three
/// corners in turn where it has none; none for one not a list of triangles, or whose indices
/// name no corner or leave a triangle short.
#[test]
fn a_meshs_geometry_is_its_corners_and_triangles() {
    let square = vec![[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [1.0, 1.0, 0.0], [0.0, 1.0, 0.0]];
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, square.clone());
    mesh.insert_indices(Indices::U16(vec![0, 1, 2, 0, 2, 3]));
    let read = geometry(&mesh).unwrap();
    assert_eq!(read.positions, square);
    assert_eq!(read.indices, vec![0, 1, 2, 0, 2, 3]);

    let mut listed = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    let six: Vec<[f32; 3]> = (0..6).map(|at| [at as f32, 0.0, 0.0]).collect();
    listed.insert_attribute(Mesh::ATTRIBUTE_POSITION, six);
    assert_eq!(geometry(&listed).unwrap().indices, vec![0, 1, 2, 3, 4, 5]);

    mesh.insert_indices(Indices::U32(vec![0, 1, 4]));
    assert!(geometry(&mesh).is_none(), "an index past the corners");
    mesh.insert_indices(Indices::U32(vec![0, 1, 2, 3]));
    assert!(geometry(&mesh).is_none(), "a triangle short");

    let mut lines = Mesh::new(PrimitiveTopology::LineList, RenderAssetUsages::default());
    lines.insert_attribute(Mesh::ATTRIBUTE_POSITION, square);
    assert!(geometry(&lines).is_none(), "lines");
}
