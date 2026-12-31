use bevy_asset::RenderAssetUsages;
use bevy_mesh::{
    MeshVertexBufferLayouts, PrimitiveTopology, VertexAttributeDescriptor, VertexAttributeValues,
    VertexFormat,
};
use bevy_render::render_resource::{FragmentState, VertexState};

use super::*;
use crate::asset::MESH_COLOR_BYTES;

/// A triangle with positions, normals and, where given, vertex colors in `colors`: four floats a
/// color, or four bytes.
fn triangle(colors: Option<VertexFormat>) -> Mesh {
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, vec![[0.0, 0.0, 0.0]; 3]);
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, vec![[0.0, 0.0, 1.0]; 3]);
    match colors {
        Some(VertexFormat::Float32x4) => {
            mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, vec![[1.0, 0.0, 0.0, 1.0]; 3]);
        }
        Some(VertexFormat::Unorm8x4) => mesh.insert_attribute(
            MESH_COLOR_BYTES,
            VertexAttributeValues::Unorm8x4(vec![[255, 0, 0, 255]; 3]),
        ),
        Some(other) => panic!("no colors are kept as {other:?}"),
        None => {}
    }
    mesh
}

/// A pipeline reading `mesh` as Bevy's makes one: its positions at 0, its normals at 1, and its
/// colors, where it has them, at `colors` - 5 in the main pass and 7 in the prepass - with the
/// switches that go with each.
fn pipeline(mesh: &Mesh, colors: u32) -> (RenderPipelineDescriptor, MeshVertexBufferLayoutRef) {
    let layout = mesh.get_mesh_vertex_buffer_layout(&mut MeshVertexBufferLayouts::default());
    let mut read: Vec<VertexAttributeDescriptor> = vec![
        Mesh::ATTRIBUTE_POSITION.at_shader_location(0),
        Mesh::ATTRIBUTE_NORMAL.at_shader_location(1),
    ];
    let mut defs: Vec<ShaderDefVal> = vec!["VERTEX_POSITIONS".into(), "VERTEX_NORMALS".into()];
    if layout.0.contains(Mesh::ATTRIBUTE_COLOR) {
        read.push(Mesh::ATTRIBUTE_COLOR.at_shader_location(colors));
        defs.push("VERTEX_COLORS".into());
    }
    let descriptor = RenderPipelineDescriptor {
        vertex: VertexState {
            shader_defs: defs.clone(),
            buffers: vec![layout.0.get_layout(&read).unwrap()],
            ..VertexState::default()
        },
        fragment: Some(FragmentState { shader_defs: defs, ..FragmentState::default() }),
        ..RenderPipelineDescriptor::default()
    };
    (descriptor, layout)
}

/// The locations a pipeline reads its vertices at, in order.
fn locations(descriptor: &RenderPipelineDescriptor) -> Vec<u32> {
    descriptor.vertex.buffers[0].attributes.iter().map(|read| read.shader_location).collect()
}

/// Whether a list of switches turns vertex colors on.
fn colors_on(defs: &[ShaderDefVal]) -> bool {
    defs.iter().any(|def| matches!(def, ShaderDefVal::Bool(name, true) if name == "VERTEX_COLORS"))
}

/// A material that does not ask reads no colors, in either pass, whatever location Bevy gave
/// them and whether they are floats or bytes; the rest of a vertex is read as before, from the same
/// bytes.
#[test]
fn a_material_that_does_not_ask_reads_no_vertex_colors() {
    for format in [VertexFormat::Float32x4, VertexFormat::Unorm8x4] {
        for colors in [5, 7] {
            let (mut descriptor, layout) = pipeline(&triangle(Some(format)), colors);
            let stride = descriptor.vertex.buffers[0].array_stride;
            let kept: Vec<_> = descriptor.vertex.buffers[0].attributes[..2].to_vec();

            leave_out_vertex_colors(&mut descriptor, &layout).unwrap();

            let pass = format!("pass reading {format:?} colors at {colors}");
            assert_eq!(locations(&descriptor), [0, 1], "{pass}");
            assert_eq!(descriptor.vertex.buffers[0].attributes, kept, "{pass}");
            assert_eq!(
                descriptor.vertex.buffers[0].array_stride, stride,
                "the mesh's vertices as ever"
            );
            assert!(!colors_on(&descriptor.vertex.shader_defs), "{pass}");
            assert!(!colors_on(&descriptor.fragment.as_ref().unwrap().shader_defs));
            assert_eq!(
                descriptor.vertex.shader_defs,
                ["VERTEX_POSITIONS".into(), "VERTEX_NORMALS".into()],
                "every other switch kept"
            );
        }
    }
}

/// Colors kept as bytes are read as bytes, a quarter of the floats' size in every vertex, by the
/// same attribute a shader reads floats from.
#[test]
fn colors_kept_as_bytes_are_read_as_bytes() {
    let (floats, _) = pipeline(&triangle(Some(VertexFormat::Float32x4)), 5);
    let (bytes, _) = pipeline(&triangle(Some(VertexFormat::Unorm8x4)), 5);

    let read = |descriptor: &RenderPipelineDescriptor| {
        let colors = descriptor.vertex.buffers[0].attributes.iter();
        colors.filter(|read| read.shader_location == 5).map(|read| read.format).collect::<Vec<_>>()
    };
    assert_eq!(read(&floats), [VertexFormat::Float32x4]);
    assert_eq!(read(&bytes), [VertexFormat::Unorm8x4]);
    assert_eq!(
        floats.vertex.buffers[0].array_stride - bytes.vertex.buffers[0].array_stride,
        12,
        "four bytes a color in place of sixteen"
    );
}

/// A mesh with no colors has nothing to leave out.
#[test]
fn a_mesh_with_no_colors_is_drawn_as_bevy_made_it() {
    let (mut descriptor, layout) = pipeline(&triangle(None), 5);
    let made = descriptor.clone();

    leave_out_vertex_colors(&mut descriptor, &layout).unwrap();

    assert_eq!(descriptor, made);
}

/// Its pipelines are told apart by whether it asks, which is all it binds.
#[test]
fn whether_it_asks_is_what_its_pipelines_are_told_apart_by() {
    assert!(SurfaceExtension { vertex_colors: true }.bind_group_data());
    assert!(!SurfaceExtension::default().bind_group_data(), "off as it starts");
    assert!(surface(StandardMaterial::default(), true).extension.vertex_colors);
}

/// The Inspector's Add Component offers a game's surface material, and not Bevy's own, which only
/// the engine's drawings are drawn with.
#[test]
fn a_game_is_offered_its_surface_material_and_not_bevys() {
    let world = crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
    let offered: Vec<String> =
        world.addable_components().unwrap().into_iter().map(|(name, _)| name).collect();
    assert!(
        offered
            .iter()
            .any(|name| name
                == "MeshMaterial3d<ExtendedMaterial<StandardMaterial, SurfaceExtension>>"),
        "{offered:?}"
    );
    assert!(!offered.iter().any(|name| name == "MeshMaterial3d<StandardMaterial>"));
}

/// Bindless where Bevy's standard material is: binding nothing, it takes nothing from the
/// standard material's slab.
#[test]
fn a_surface_material_is_bindless_as_the_standard_material_is() {
    use bevy_render::render_resource::AsBindGroup as _;

    assert_eq!(
        SurfaceMaterial::bindless_slot_count(),
        StandardMaterial::bindless_slot_count(),
        "combined, it is bindless only if both halves are"
    );
    let combined = SurfaceMaterial::bindless_descriptor().expect("bindless");
    let standard = StandardMaterial::bindless_descriptor().expect("bindless");
    assert_eq!(combined.resources.len(), standard.resources.len());
    assert_eq!(combined.buffers.len(), standard.buffers.len());
    assert_eq!(combined.index_tables.len(), standard.index_tables.len());
}
