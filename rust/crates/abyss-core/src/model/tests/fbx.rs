//! An FBX or an OBJ read by ufbx and imported as a glTF is: what the files this module writes come
//! to, in meters, +Y up and right-handed, labeled as a glTF's parts are.

use std::collections::HashMap;
use std::f32::consts::FRAC_PI_2;
use std::path::Path;

use bevy_math::{Mat4, Quat, Vec3};
use bevy_mesh::{Mesh, VertexAttributeValues};
use bevy_transform::components::Transform;

use super::{float3, float4, folder, imported, indices};
use crate::error::AbyssError;
use crate::import::{ImportAxes, ImportSettings, ImportTextureType, ImportWrap};
use crate::model::animation::{Interpolation, Property, animation_of, read_bytes};
use crate::model::fbx;
use crate::model::scene::{Alpha, Description};
use crate::model::source::{Channel, Clip, Source};

/// The repository's checkerboard, a PNG.
const PNG: &[u8] = include_bytes!("../../../../../../assets/textures/checker.png");

/// What an FBX this module writes holds besides its square.
#[derive(Default)]
pub(super) struct Fbx<'a> {
    /// Where its texture's image is, as the file names it relative to itself.
    pub texture: &'a str,
    /// The image the file carries inside it, if it carries one.
    pub carried: Option<&'a [u8]>,
    /// Whether the node drawing the square is half a meter further toward the file's back, turned
    /// a quarter about the file's up and scaled one, two and three along its axes.
    pub turned: bool,
    /// Whether its texture is linked to the material's `TransparentColor` as well, as an exporter links
    /// an image whose alpha the surface is seen through.
    pub see_through: bool,
    /// Whether its texture is moved in UV space: scaled a half and a quarter, then moved a quarter
    /// and a half, as the file's texture `Scaling` and `Translation` say.
    pub moved: bool,
    /// The material's property its texture is linked to; empty for `DiffuseColor`.
    pub linked: &'a str,
}

/// An FBX file as text, written by hand as an exporter writes one: authored +Z up and -Y front, in
/// centimeters, as Blender and 3ds Max author one; a node `Parent` two meters up with a node `Quad`
/// under it, a meter along X, drawing a one-meter square in X and Z - +Z up, so it stands upright,
/// facing the file's front - painted `Paint`, a blue at half its strength whose color is a texture
/// held at a path of the exporting machine, named relative to the file, and clamped.
pub(super) fn write_fbx(path: &Path, said: &Fbx<'_>) {
    let texture = if said.texture.is_empty() { "paint.png" } else { said.texture };
    let linked = if said.linked.is_empty() { "DiffuseColor" } else { said.linked };
    let along = if said.turned { "100,50,0" } else { "100,0,0" };
    let turned = if said.turned {
        "\n\t\t\tP: \"Lcl Rotation\", \"Lcl Rotation\", \"\", \"A\",0,0,90\
         \n\t\t\tP: \"Lcl Scaling\", \"Lcl Scaling\", \"\", \"A\",1,2,3"
    } else {
        ""
    };
    let video = said.carried.map_or_else(String::new, |bytes| {
        let encoded = base64::Engine::encode(&base64::engine::general_purpose::STANDARD, bytes);
        format!(
            "\tVideo: 5000, \"Video::Paint\", \"Clip\" {{\n\t\tType: \"Clip\"\n\
             \t\tFileName: \"D:/exporting/machine/{texture}\"\n\
             \t\tRelativeFilename: \"{texture}\"\n\t\tContent: , \"{encoded}\"\n\t}}\n"
        )
    });
    let video_link = if said.carried.is_some() { "\tC: \"OO\",5000,4000\n" } else { "" };
    let see_through =
        if said.see_through { "\tC: \"OP\",4000,3000, \"TransparentColor\"\n" } else { "" };
    let moved = if said.moved {
        "\n\t\t\tP: \"Translation\", \"Vector\", \"\", \"A\",0.25,0.5,0\
         \n\t\t\tP: \"Scaling\", \"Vector\", \"\", \"A\",0.5,0.25,1"
    } else {
        ""
    };

    let text = format!(
        r#"; FBX 7.4.0 project file
FBXHeaderExtension:  {{
	FBXHeaderVersion: 1003
	FBXVersion: 7400
}}
GlobalSettings:  {{
	Version: 1000
	Properties70:  {{
		P: "UpAxis", "int", "Integer", "",2
		P: "UpAxisSign", "int", "Integer", "",1
		P: "FrontAxis", "int", "Integer", "",1
		P: "FrontAxisSign", "int", "Integer", "",-1
		P: "CoordAxis", "int", "Integer", "",0
		P: "CoordAxisSign", "int", "Integer", "",1
		P: "UnitScaleFactor", "double", "Number", "",1
		P: "OriginalUnitScaleFactor", "double", "Number", "",1
	}}
}}
Objects:  {{
	Geometry: 1000, "Geometry::Quad", "Mesh" {{
		Vertices: *12 {{
			a: 0,0,0,100,0,0,100,0,100,0,0,100
		}}
		PolygonVertexIndex: *4 {{
			a: 0,1,2,-4
		}}
		GeometryVersion: 124
		LayerElementNormal: 0 {{
			Version: 102
			Name: ""
			MappingInformationType: "ByPolygonVertex"
			ReferenceInformationType: "Direct"
			Normals: *12 {{
				a: 0,-1,0,0,-1,0,0,-1,0,0,-1,0
			}}
		}}
		LayerElementUV: 0 {{
			Version: 101
			Name: "UVMap"
			MappingInformationType: "ByPolygonVertex"
			ReferenceInformationType: "IndexToDirect"
			UV: *8 {{
				a: 0,0,1,0,1,1,0,1
			}}
			UVIndex: *4 {{
				a: 0,1,2,3
			}}
		}}
		LayerElementMaterial: 0 {{
			Version: 101
			Name: ""
			MappingInformationType: "AllSame"
			ReferenceInformationType: "IndexToDirect"
			Materials: *1 {{
				a: 0
			}}
		}}
		Layer: 0 {{
			Version: 100
			LayerElement:  {{
				Type: "LayerElementNormal"
				TypedIndex: 0
			}}
			LayerElement:  {{
				Type: "LayerElementUV"
				TypedIndex: 0
			}}
			LayerElement:  {{
				Type: "LayerElementMaterial"
				TypedIndex: 0
			}}
		}}
	}}
	Model: 2000, "Model::Parent", "Null" {{
		Version: 232
		Properties70:  {{
			P: "Lcl Translation", "Lcl Translation", "", "A",0,0,200
		}}
	}}
	Model: 2001, "Model::Quad", "Mesh" {{
		Version: 232
		Properties70:  {{
			P: "Lcl Translation", "Lcl Translation", "", "A",{along}{turned}
		}}
	}}
	Material: 3000, "Material::Paint", "" {{
		Version: 102
		ShadingModel: "phong"
		Properties70:  {{
			P: "DiffuseColor", "Color", "", "A",0.25,0.5,0.75
			P: "DiffuseFactor", "Number", "", "A",0.5
		}}
	}}
	Texture: 4000, "Texture::Paint", "" {{
		Type: "TextureVideoClip"
		Version: 202
		TextureName: "Texture::Paint"
		FileName: "D:/exporting/machine/{texture}"
		RelativeFilename: "{texture}"
		Properties70:  {{
			P: "WrapModeU", "enum", "", "",1
			P: "WrapModeV", "enum", "", "",1{moved}
		}}
	}}
{video}}}
Connections:  {{
	C: "OO",2000,0
	C: "OO",2001,2000
	C: "OO",1000,2001
	C: "OO",3000,2001
	C: "OP",4000,3000, "{linked}"
{see_through}{video_link}}}
"#
    );
    std::fs::write(path, text).expect("the FBX");
}

/// An FBX rig as text, written by hand as an exporter writes one, authored +Z up and -Y front in
/// centimeters: a node `Body` drawing a strip ten centimeters wide and two meters tall, skinned to
/// a bone `Root` and a bone `Tip` a meter above it - its foot held by `Root`, one corner of its
/// head by `Tip` three times as much as by `Root`, in weights left short of a whole, and the other
/// by no bone - and a blend shape `Raised`. Its clip `Bend` turns `Tip` a quarter about the file's
/// up and moves `Root` a meter toward the file's back, in a second; a clip it gives no name makes
/// `Tip` twice as long front to back, from its first second to its second; `Raise` moves `Raised`'s
/// weight from zero to the whole of it; and `Still` moves nothing.
pub(super) const RIG: &str = r#"; FBX 7.4.0 project file
FBXHeaderExtension:  {
	FBXHeaderVersion: 1003
	FBXVersion: 7400
}
GlobalSettings:  {
	Version: 1000
	Properties70:  {
		P: "UpAxis", "int", "Integer", "",2
		P: "UpAxisSign", "int", "Integer", "",1
		P: "FrontAxis", "int", "Integer", "",1
		P: "FrontAxisSign", "int", "Integer", "",-1
		P: "CoordAxis", "int", "Integer", "",0
		P: "CoordAxisSign", "int", "Integer", "",1
		P: "UnitScaleFactor", "double", "Number", "",1
		P: "OriginalUnitScaleFactor", "double", "Number", "",1
	}
}
Objects:  {
	Geometry: 1000, "Geometry::Strip", "Mesh" {
		Vertices: *12 {
			a: 0,0,0,10,0,0,10,0,200,0,0,200
		}
		PolygonVertexIndex: *4 {
			a: 0,1,2,-4
		}
		GeometryVersion: 124
	}
	Geometry: 1001, "Geometry::Raised", "Shape" {
		Version: 100
		Indexes: *1 {
			a: 3
		}
		Vertices: *3 {
			a: 0,0,10
		}
		Normals: *3 {
			a: 0,0,0
		}
	}
	Model: 2000, "Model::Body", "Mesh" {
		Version: 232
	}
	Model: 2100, "Model::Root", "LimbNode" {
		Version: 232
	}
	Model: 2101, "Model::Tip", "LimbNode" {
		Version: 232
		Properties70:  {
			P: "Lcl Translation", "Lcl Translation", "", "A",0,0,100
		}
	}
	NodeAttribute: 2200, "NodeAttribute::Root", "LimbNode" {
		TypeFlags: "Skeleton"
	}
	NodeAttribute: 2201, "NodeAttribute::Tip", "LimbNode" {
		TypeFlags: "Skeleton"
	}
	Deformer: 5000, "Deformer::Skin", "Skin" {
		Version: 101
		Link_DeformAcuracy: 50
	}
	Deformer: 5001, "SubDeformer::Root", "Cluster" {
		Version: 100
		Indexes: *3 {
			a: 0,1,2
		}
		Weights: *3 {
			a: 1,1,0.5
		}
		Transform: *16 {
			a: 1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1
		}
		TransformLink: *16 {
			a: 1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1
		}
	}
	Deformer: 5002, "SubDeformer::Tip", "Cluster" {
		Version: 100
		Indexes: *1 {
			a: 2
		}
		Weights: *1 {
			a: 1.5
		}
		Transform: *16 {
			a: 1,0,0,0,0,1,0,0,0,0,1,0,0,0,-100,1
		}
		TransformLink: *16 {
			a: 1,0,0,0,0,1,0,0,0,0,1,0,0,0,100,1
		}
	}
	Deformer: 5100, "Deformer::Morph", "BlendShape" {
		Version: 100
	}
	Deformer: 5101, "SubDeformer::Raised", "BlendShapeChannel" {
		Version: 100
		Properties70:  {
			P: "DeformPercent", "Number", "", "A",0
		}
		FullWeights: *1 {
			a: 100
		}
	}
	AnimationStack: 6000, "AnimStack::Bend", "" {
		Properties70:  {
			P: "LocalStop", "KTime", "Time", "",46186158000
			P: "ReferenceStop", "KTime", "Time", "",46186158000
		}
	}
	AnimationLayer: 6001, "AnimLayer::BaseLayer", "" {
	}
	AnimationCurveNode: 6002, "AnimCurveNode::R", "" {
		Properties70:  {
			P: "d|X", "Number", "", "A",0
			P: "d|Y", "Number", "", "A",0
			P: "d|Z", "Number", "", "A",0
		}
	}
	AnimationCurve: 6003, "AnimCurve::", "" {
		Default: 0
		KeyVer: 4009
		KeyTime: *2 {
			a: 0,46186158000
		}
		KeyValueFloat: *2 {
			a: 0,90
		}
		KeyAttrFlags: *1 {
			a: 4
		}
		KeyAttrDataFloat: *4 {
			a: 0,0,0,0
		}
		KeyAttrRefCount: *1 {
			a: 2
		}
	}
	AnimationCurveNode: 6004, "AnimCurveNode::T", "" {
		Properties70:  {
			P: "d|X", "Number", "", "A",0
			P: "d|Y", "Number", "", "A",0
			P: "d|Z", "Number", "", "A",0
		}
	}
	AnimationCurve: 6005, "AnimCurve::", "" {
		Default: 0
		KeyVer: 4009
		KeyTime: *2 {
			a: 0,46186158000
		}
		KeyValueFloat: *2 {
			a: 0,100
		}
		KeyAttrFlags: *1 {
			a: 4
		}
		KeyAttrDataFloat: *4 {
			a: 0,0,0,0
		}
		KeyAttrRefCount: *1 {
			a: 2
		}
	}
	AnimationCurveNode: 6006, "AnimCurveNode::DeformPercent", "" {
		Properties70:  {
			P: "d|DeformPercent", "Number", "", "A",0
		}
	}
	AnimationCurve: 6007, "AnimCurve::", "" {
		Default: 0
		KeyVer: 4009
		KeyTime: *2 {
			a: 0,46186158000
		}
		KeyValueFloat: *2 {
			a: 0,100
		}
		KeyAttrFlags: *1 {
			a: 4
		}
		KeyAttrDataFloat: *4 {
			a: 0,0,0,0
		}
		KeyAttrRefCount: *1 {
			a: 2
		}
	}
	AnimationStack: 6200, "AnimStack::Raise", "" {
	}
	AnimationLayer: 6201, "AnimLayer::BaseLayer", "" {
	}
	AnimationStack: 6300, "AnimStack::Still", "" {
	}
	AnimationLayer: 6301, "AnimLayer::BaseLayer", "" {
	}
	AnimationStack: 6100, "AnimStack::", "" {
		Properties70:  {
			P: "LocalStart", "KTime", "Time", "",46186158000
			P: "LocalStop", "KTime", "Time", "",92372316000
			P: "ReferenceStart", "KTime", "Time", "",46186158000
			P: "ReferenceStop", "KTime", "Time", "",92372316000
		}
	}
	AnimationLayer: 6101, "AnimLayer::BaseLayer", "" {
	}
	AnimationCurveNode: 6102, "AnimCurveNode::S", "" {
		Properties70:  {
			P: "d|X", "Number", "", "A",1
			P: "d|Y", "Number", "", "A",1
			P: "d|Z", "Number", "", "A",1
		}
	}
	AnimationCurve: 6103, "AnimCurve::", "" {
		Default: 1
		KeyVer: 4009
		KeyTime: *2 {
			a: 46186158000,92372316000
		}
		KeyValueFloat: *2 {
			a: 1,2
		}
		KeyAttrFlags: *1 {
			a: 4
		}
		KeyAttrDataFloat: *4 {
			a: 0,0,0,0
		}
		KeyAttrRefCount: *1 {
			a: 2
		}
	}
}
Connections:  {
	C: "OO",2000,0
	C: "OO",2100,0
	C: "OO",2101,2100
	C: "OO",2200,2100
	C: "OO",2201,2101
	C: "OO",1000,2000
	C: "OO",5000,1000
	C: "OO",5001,5000
	C: "OO",5002,5000
	C: "OO",2100,5001
	C: "OO",2101,5002
	C: "OO",5100,1000
	C: "OO",5101,5100
	C: "OO",1001,5101
	C: "OO",6001,6000
	C: "OO",6002,6001
	C: "OO",6004,6001
	C: "OP",6002,2101, "Lcl Rotation"
	C: "OP",6003,6002, "d|Z"
	C: "OP",6004,2100, "Lcl Translation"
	C: "OP",6005,6004, "d|Y"
	C: "OP",6006,5101, "DeformPercent"
	C: "OP",6007,6006, "d|DeformPercent"
	C: "OO",6101,6100
	C: "OO",6102,6101
	C: "OP",6102,2101, "Lcl Scaling"
	C: "OP",6103,6102, "d|Y"
	C: "OO",6201,6200
	C: "OO",6006,6201
	C: "OO",6301,6300
}
"#;

/// An OBJ and the `.mtl` it names: a node `Crate` with a one-meter square standing in X and Y,
/// half of it `Wood`, an orange whose color is `wood.png`, its normal map `normal.png`, and half
/// `Metal`, a gray half seen through, a metal giving off an orange light.
pub(super) fn write_obj(path: &Path) {
    let obj = "# A crate's side.
mtllib crate.mtl
o Crate
v 0 0 0
v 1 0 0
v 1 1 0
v 0 1 0
vt 0 0
vt 1 0
vt 1 1
vt 0 1
vn 0 0 1
usemtl Wood
f 1/1/1 2/2/1 3/3/1
usemtl Metal
f 1/1/1 3/3/1 4/4/1
";
    let mtl = "newmtl Wood
Kd 0.8 0.5 0.25
d 1
map_Kd wood.png
norm normal.png

newmtl Metal
Kd 0.5 0.5 0.5
d 0.5
Ke 1 0.5 0
Pm 1
";
    std::fs::write(path, obj).expect("the OBJ");
    std::fs::write(path.with_file_name("crate.mtl"), mtl).expect("its .mtl");
}

fn near(got: [f32; 3], want: [f32; 3]) {
    assert!(
        got.iter().zip(want).all(|(got, want)| (got - want).abs() < 1e-5),
        "{got:?} is not {want:?}"
    );
}

fn float2(mesh: &Mesh) -> Vec<[f32; 2]> {
    match mesh.attribute(Mesh::ATTRIBUTE_UV_0) {
        Some(bevy_mesh::VertexAttributeValues::Float32x2(values)) => values.clone(),
        other => panic!("texture coordinates, not {other:?}"),
    }
}

/// A node's transform as Bevy keeps one.
fn transform_of(described: &Description, node: usize) -> Transform {
    let node = &described.nodes[node];
    Transform {
        translation: Vec3::from_array(node.translation),
        rotation: Quat::from_array(node.rotation),
        scale: Vec3::from_array(node.scale),
    }
}

/// Where `node` is in the world, each node posed as `pose` says, or as `described` has it.
fn world(described: &Description, pose: &HashMap<usize, Transform>, node: usize) -> Mat4 {
    let local = pose.get(&node).copied().unwrap_or_else(|| transform_of(described, node));
    let local = Mat4::from(local.compute_affine());
    match described.nodes.iter().position(|parent| parent.children.contains(&node)) {
        Some(parent) => world(described, pose, parent) * local,
        None => local,
    }
}

/// Where `vertex` of `read`'s one primitive is drawn by its one skin, its joints posed as `pose`
/// says: each joint's world and its inverse bind matrix, by how much the joint holds it, as Bevy
/// skins a vertex.
fn skinned(read: &Source, pose: &HashMap<usize, Transform>, vertex: usize) -> [f32; 3] {
    let (skin, mesh) = (&read.skins[0], &read.primitives[0].mesh);
    let Some(VertexAttributeValues::Uint16x4(joints)) = mesh.attribute(Mesh::ATTRIBUTE_JOINT_INDEX)
    else {
        panic!("joints as four u16s");
    };
    let position = Vec3::from_array(float3(mesh, Mesh::ATTRIBUTE_POSITION)[vertex]);
    let weights = float4(mesh, Mesh::ATTRIBUTE_JOINT_WEIGHT)[vertex];
    joints[vertex]
        .iter()
        .zip(weights)
        .map(|(&joint, weight)| {
            let joint = usize::from(joint);
            let bound =
                world(&read.description, pose, skin.joints[joint]) * skin.inverse_binds[joint];
            bound.transform_point3(position) * weight
        })
        .sum::<Vec3>()
        .to_array()
}

/// Each node `clip` moves, as at its last key.
fn at_end(described: &Description, clip: &Clip) -> HashMap<usize, Transform> {
    let mut pose = HashMap::new();
    for channel in clip.channels.iter().filter(|channel| channel.property != Property::Weights) {
        let posed =
            pose.entry(channel.node).or_insert_with(|| transform_of(described, channel.node));
        let last = &channel.values[channel.values.len() - channel.property.width()..];
        match channel.property {
            Property::Translation => posed.translation = Vec3::from_slice(last),
            Property::Rotation => posed.rotation = Quat::from_slice(last),
            Property::Scale => posed.scale = Vec3::from_slice(last),
            Property::Weights => {}
        }
    }
    pose
}

/// The channel of `clip` moving `property` of `node`.
fn channel_of(clip: &Clip, node: usize, property: Property) -> &Channel {
    clip.channels
        .iter()
        .find(|channel| channel.node == node && channel.property == property)
        .unwrap_or_else(|| panic!("{property:?} of node {node} moved by {}", clip.name))
}

/// The last of a channel's keys, three numbers wide.
fn last3(channel: &Channel) -> [f32; 3] {
    channel.values[channel.values.len() - 3..].try_into().unwrap()
}

/// An FBX authored +Z up in centimeters is read upright in meters, with no node turned to make it
/// so: its square stands in X and Y facing +Z, its texture coordinates start at the image's head,
/// and it is labeled as a glTF's parts are.
#[test]
fn an_fbx_authored_z_up_in_centimeters_is_read_upright_in_meters() {
    let root = folder("fbx-upright");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx::default());

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    let names: Vec<&str> = described.nodes.iter().map(|node| node.name.as_str()).collect();
    assert_eq!(names, ["Parent", "Quad"]);
    assert_eq!(
        (described.roots.as_slice(), described.nodes[0].children.as_slice()),
        (&[0][..], &[1][..])
    );
    near(described.nodes[0].translation, [0.0, 2.0, 0.0]);
    assert_eq!(described.nodes[0].rotation, [0.0, 0.0, 0.0, 1.0], "no node turned");
    near(described.nodes[1].translation, [1.0, 0.0, 0.0]);
    assert_eq!(described.nodes[1].mesh, Some(0));
    assert_eq!(described.meshes[0].primitives[0].name, "Quad.Paint");
    assert_eq!(described.meshes[0].primitives[0].material, Some(0));

    let [primitive] = &read.primitives[..] else { panic!("one primitive") };
    assert_eq!((primitive.label.as_str(), primitive.name.as_str()), ("Mesh0/Primitive0", "Quad"));
    for (got, want) in float3(&primitive.mesh, Mesh::ATTRIBUTE_POSITION).into_iter().zip([
        [0.0, 0.0, 0.0],
        [1.0, 0.0, 0.0],
        [1.0, 1.0, 0.0],
        [0.0, 1.0, 0.0],
    ]) {
        near(got, want);
    }
    assert_eq!(float3(&primitive.mesh, Mesh::ATTRIBUTE_NORMAL), [[0.0, 0.0, 1.0]; 4]);
    assert_eq!(float2(&primitive.mesh), [[0.0, 1.0], [1.0, 1.0], [1.0, 0.0], [0.0, 0.0]]);
    assert_eq!(indices(&primitive.mesh), [0, 1, 2, 2, 3, 0]);
    assert!(primitive.mesh.attribute(Mesh::ATTRIBUTE_JOINT_INDEX).is_none(), "no skin");
    assert!(read.skins.is_empty() && read.clips.is_empty(), "nothing to bend or move");
}

/// An FBX's skin is a joint for each bone that holds its mesh, each vertex held by its strongest,
/// by how much each holds it, made a whole; a vertex no bone holds is held by the node drawing the
/// mesh, a joint more. Each joint is bound so that, posed as the file has it, every vertex is drawn
/// where it is.
#[test]
fn an_fbx_skin_binds_each_vertex_where_it_is_drawn() {
    let root = folder("fbx-skin");
    let source = root.join("rig.fbx");
    std::fs::write(&source, RIG).unwrap();

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    let node = |name: &str| described.nodes.iter().position(|node| node.name == name).unwrap();
    let [skin] = &read.skins[..] else { panic!("one skin") };
    assert_eq!(skin.joints, [node("Root"), node("Tip"), node("Body")]);
    assert_eq!(skin.meshes, ["Mesh0/Primitive0"]);
    near(described.nodes[node("Tip")].translation, [0.0, 1.0, 0.0]);
    // Tip bound a meter up, which is +Y.
    let binds = [Mat4::IDENTITY, Mat4::from_translation(Vec3::NEG_Y), Mat4::IDENTITY];
    for (got, want) in skin.inverse_binds.iter().zip(binds) {
        assert!(got.abs_diff_eq(want, 1e-5), "{got} is not {want}");
    }

    let mesh = &read.primitives[0].mesh;
    let Some(VertexAttributeValues::Uint16x4(joints)) = mesh.attribute(Mesh::ATTRIBUTE_JOINT_INDEX)
    else {
        panic!("joints as four u16s");
    };
    assert_eq!(joints, &[[0, 0, 0, 0], [0, 0, 0, 0], [1, 0, 0, 0], [2, 0, 0, 0]]);
    assert_eq!(
        float4(mesh, Mesh::ATTRIBUTE_JOINT_WEIGHT),
        [[1.0, 0.0, 0.0, 0.0], [1.0, 0.0, 0.0, 0.0], [0.75, 0.25, 0.0, 0.0], [1.0, 0.0, 0.0, 0.0]]
    );

    let corners = float3(mesh, Mesh::ATTRIBUTE_POSITION);
    near(corners[2], [0.1, 2.0, 0.0]);
    for (vertex, &corner) in corners.iter().enumerate() {
        near(skinned(&read, &HashMap::new(), vertex), corner);
    }
}

/// [`RIG`] with three bones more that hold no vertex: `Motion`, which `Root` is put under, and
/// `Grapple` half a meter above it, under it too; and `Prop`, a skeleton of its own at the top, three
/// meters aside.
fn rig_with_more_bones() -> String {
    let models = r#"Model: 2102, "Model::Motion", "LimbNode" {
		Version: 232
	}
	Model: 2103, "Model::Grapple", "LimbNode" {
		Version: 232
		Properties70:  {
			P: "Lcl Translation", "Lcl Translation", "", "A",0,0,50
		}
	}
	Model: 2104, "Model::Prop", "LimbNode" {
		Version: 232
		Properties70:  {
			P: "Lcl Translation", "Lcl Translation", "", "A",300,0,0
		}
	}
	NodeAttribute: 2202, "NodeAttribute::Motion", "LimbNode" {
		TypeFlags: "Skeleton"
	}
	NodeAttribute: 2203, "NodeAttribute::Grapple", "LimbNode" {
		TypeFlags: "Skeleton"
	}
	NodeAttribute: 2204, "NodeAttribute::Prop", "LimbNode" {
		TypeFlags: "Skeleton"
	}
	NodeAttribute: 2200, "NodeAttribute::Root", "LimbNode" {"#;
    let connections = r#"C: "OO",2102,0
	C: "OO",2100,2102
	C: "OO",2103,2102
	C: "OO",2104,0
	C: "OO",2202,2102
	C: "OO",2203,2103
	C: "OO",2204,2104"#;

    let rig = RIG
        .replace(r#"NodeAttribute: 2200, "NodeAttribute::Root", "LimbNode" {"#, models)
        .replace(r#"C: "OO",2100,0"#, connections);
    assert!(
        rig.contains("Model::Grapple") && rig.contains(r#"C: "OO",2100,2102"#),
        "the rig as written"
    );
    rig
}

/// A bone that holds no vertex is a joint of the skin whose bones share its topmost bone, after the
/// joints the skin's clusters make, bound where it stands, every vertex still drawn where it is; and
/// a bone of a skeleton no skin is bound to is no joint.
#[test]
fn an_fbx_bone_that_holds_no_vertex_is_a_joint_of_its_skeletons_skin() {
    let root = folder("fbx-bones");
    let source = root.join("rig.fbx");
    std::fs::write(&source, rig_with_more_bones()).unwrap();

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    let node = |name: &str| described.nodes.iter().position(|node| node.name == name).unwrap();
    let [skin] = &read.skins[..] else { panic!("one skin") };
    assert_eq!(skin.joints[..3], [node("Root"), node("Tip"), node("Body")]);

    let mut more = skin.joints[3..].to_vec();
    more.sort_unstable();
    let mut want = vec![node("Motion"), node("Grapple")];
    want.sort_unstable();
    assert_eq!(more, want, "Prop is {}", node("Prop"));
    assert_eq!(skin.inverse_binds.len(), skin.joints.len());

    // Grapple half a meter up, which is +Y.
    for (joint, bind) in [
        (node("Motion"), Mat4::IDENTITY),
        (node("Grapple"), Mat4::from_translation(Vec3::new(0.0, -0.5, 0.0))),
    ] {
        let at = skin.joints.iter().position(|&each| each == joint).unwrap();
        let got = skin.inverse_binds[at];
        assert!(got.abs_diff_eq(bind, 1e-5), "{got} is not {bind}");
    }

    let corners = float3(&read.primitives[0].mesh, Mesh::ATTRIBUTE_POSITION);
    for (vertex, &corner) in corners.iter().enumerate() {
        near(skinned(&read, &HashMap::new(), vertex), corner);
    }
}

/// Each of an FBX's clips is its keys baked a straight line apart, from zero, each turned as the
/// node it moves is: a node at the top's place as ufbx gives it, any other's turned, a rotation
/// turned about, a scale along the turned axes. A blend shape's Deform Percent a clip moves is a
/// channel of the weights of the node drawing its mesh, a hundred percent a weight of one.
#[test]
fn an_fbx_clip_is_baked_into_keys_turned_as_its_nodes_are() {
    let root = folder("fbx-clips");
    let source = root.join("rig.fbx");
    std::fs::write(&source, RIG).unwrap();

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    let node = |name: &str| described.nodes.iter().position(|node| node.name == name).unwrap();
    let names: Vec<&str> = read.clips.iter().map(|clip| clip.name.as_str()).collect();
    // Still, the third in the file, left out as it moves nothing; the fourth named by its place, as
    // it has no name.
    assert_eq!(names, ["Bend", "Raise", "Animation3"]);
    assert_eq!(read.morph_channels, 0);
    let [raised] = &read.clips[1].channels[..] else { panic!("Raised's weight") };
    assert!(described.nodes[raised.node].mesh.is_some(), "on the node drawing the mesh");
    assert_eq!(
        (raised.property, raised.times.as_slice(), raised.values.as_slice()),
        (Property::Weights, &[0.0, 1.0][..], &[0.0, 1.0][..])
    );

    let (bend, grow) = (&read.clips[0], &read.clips[2]);
    let turned = channel_of(bend, node("Tip"), Property::Rotation);
    assert_eq!(turned.interpolation, Interpolation::Linear);
    assert_eq!((turned.times.first(), turned.times.last()), (Some(&0.0), Some(&1.0)));
    // A quarter about the file's up is a quarter about +Y.
    let last = Quat::from_slice(&turned.values[turned.values.len() - 4..]);
    let quarter = Quat::from_rotation_y(FRAC_PI_2);
    assert!(last.abs_diff_eq(quarter, 1e-5) || last.abs_diff_eq(-quarter, 1e-5), "{last}");
    // A meter toward the file's back is a meter along -Z.
    near(last3(channel_of(bend, node("Root"), Property::Translation)), [0.0, 0.0, -1.0]);

    // In the file, Tip's corner goes to (0, 110, 200) cm and Root's to (10, 100, 200) cm, which +Y
    // up and in meters are (0, 2, -1.1) and (0.1, 2, -1), three parts to one; the corner no bone
    // holds stays with Body.
    let pose = at_end(described, bend);
    near(skinned(&read, &pose, 2), [0.025, 2.0, -1.075]);
    near(skinned(&read, &pose, 3), [0.0, 2.0, 0.0]);

    let grown = channel_of(grow, node("Tip"), Property::Scale);
    assert_eq!((grown.times.first(), grown.times.last()), (Some(&0.0), Some(&1.0)));
    near(last3(grown), [1.0, 1.0, 2.0]);
}

/// An FBX's skin and clips go through the import a glTF's do: written beside its meshes, each joint
/// and node named by its path, its meshes keeping their joints.
#[test]
fn an_fbx_skin_and_clips_are_imported_as_a_gltf_s_are() {
    let root = folder("fbx-animation-import");
    let source = root.join("rig.fbx");
    std::fs::write(&source, RIG).unwrap();

    let (_, meshes) = imported(&source, &ImportSettings::default());
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_JOINT_INDEX).is_some());
    let artifact = source.with_extension("abymesh");
    let file = read_bytes("test", &std::fs::read(animation_of(&artifact)).unwrap()).unwrap();
    let paths: Vec<Vec<&str>> =
        file.skins[0].joints.iter().map(|path| path.iter().map(String::as_str).collect()).collect();
    assert_eq!(paths, [vec!["Root"], vec!["Root", "Tip"], vec!["Body"]]);
    let clips: Vec<(&str, f32)> =
        file.clips.iter().map(|clip| (clip.name.as_str(), clip.duration)).collect();
    assert_eq!(clips, [("Bend", 1.0), ("Raise", 1.0), ("Animation3", 1.0)]);
}

/// A node turned and scaled is turned about and scaled along the turned axes, so every vertex is
/// where it was in the world - read in the file's terms and turned and scaled by hand here.
#[test]
fn every_vertex_of_an_fbx_is_where_it_was_in_the_world() {
    let root = folder("fbx-world");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx { turned: true, ..Fbx::default() });

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    let world =
        transform_of(described, 0).compute_affine() * transform_of(described, 1).compute_affine();
    near(described.nodes[1].scale, [1.0, 3.0, 2.0]);

    // In the file: the parent 200 cm up +Z, the square at (100, 50, 0) cm, turned a quarter about
    // +Z and scaled (1, 2, 3); a corner (100, 0, 100) goes to (100, 150, 500) cm, which +Y up and
    // in meters is (1, 5, -1.5), and the corner at the square's origin to (1, 2, -0.5).
    let corners = float3(&read.primitives[0].mesh, Mesh::ATTRIBUTE_POSITION);
    near(world.transform_point3(Vec3::from_array(corners[2])).to_array(), [1.0, 5.0, -1.5]);
    near(world.transform_point3(Vec3::from_array(corners[0])).to_array(), [1.0, 2.0, -0.5]);
}

/// An FBX's Phong is a material as ufbx makes one physically based: its color at its strength,
/// matte for want of a shininess; and its texture, clamped, found beside the model by its name,
/// though the file names a folder the model has not and a path of the machine that exported it.
#[test]
fn an_fbx_material_is_its_phong_and_its_texture_is_found_beside_it() {
    let root = folder("fbx-material");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx { texture: "maps/paint.png", ..Fbx::default() });
    std::fs::write(root.join("paint.png"), b"an image").unwrap();

    let read = fbx::read(&source, None).unwrap();
    let [material] = &read.description.materials[..] else { panic!("one material") };
    assert_eq!((material.name.as_deref(), material.label.as_str()), (Some("Paint"), "Material0"));
    assert_eq!(material.base_color, [0.125, 0.25, 0.375, 1.0]);
    assert_eq!((material.metallic, material.roughness), (0.0, 1.0));
    assert_eq!((material.alpha, material.base_color_texture), (Alpha::Opaque, Some(0)));

    let [texture] = &read.description.textures[..] else { panic!("one texture") };
    assert_eq!(texture.label, "Texture0");
    assert_eq!((texture.file.as_deref(), texture.problem.as_deref()), (Some("paint.png"), None));
    assert_eq!(texture.settings.wrap, ImportWrap::Clamp as u32);
    assert_eq!(texture.settings.wrap_v, ImportWrap::Default as u32, "clamped down as across");
    assert!(read.carried[0].is_none(), "in a file of its own");
}

/// An FBX texture moved in UV space - its file's `Scaling` and `Translation` - lays its material's
/// textures where ufbx reads it from, in the engine's UVs; one not moved lays them once.
#[test]
fn an_fbx_texture_moved_in_uv_space_is_its_materials_tiling_and_offset() {
    let root = folder("fbx-texture-moved");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx { moved: true, ..Fbx::default() });

    // ufbx reads a texture at the UV's inverse of its scale and move (`uv_to_texture`): a UV scaled
    // a half and a quarter reads its texture two and four times over.
    let read = fbx::read(&source, None).unwrap();
    let [material] = &read.description.materials[..] else { panic!("one material") };
    assert_eq!((material.tiling, material.offset), ([2.0, 4.0], [-0.5, -1.0]));

    write_fbx(&source, &Fbx::default());
    let read = fbx::read(&source, None).unwrap();
    assert_eq!(
        (read.description.materials[0].tiling, read.description.materials[0].offset),
        ([1.0, 1.0], [0.0, 0.0])
    );
}

/// A material whose image is linked to what it lets through, as an exporter writes a face painted on
/// with its alpha, is blended; one whose image is its color alone, opaque.
#[test]
fn an_fbx_material_seen_through_its_image_is_blended() {
    let root = folder("fbx-see-through");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx { see_through: true, ..Fbx::default() });

    let read = fbx::read(&source, None).unwrap();
    let [material] = &read.description.materials[..] else { panic!("one material") };
    assert_eq!((material.alpha, material.base_color_texture), (Alpha::Blend, Some(0)));
    assert_eq!(material.base_color[3], 1.0, "its alpha the image's alone");
}

/// A texture is found where the file says it is relative to it, up a folder and down another.
#[test]
fn an_fbx_texture_is_found_where_the_file_says() {
    let root = folder("fbx-texture-relative");
    std::fs::create_dir_all(root.join("models")).unwrap();
    std::fs::create_dir_all(root.join("textures")).unwrap();
    std::fs::write(root.join("textures/paint.png"), b"an image").unwrap();
    let source = root.join("models/quad.fbx");
    write_fbx(&source, &Fbx { texture: "../textures/paint.png", ..Fbx::default() });

    let read = fbx::read(&source, None).unwrap();
    assert_eq!(read.description.textures[0].file.as_deref(), Some("../textures/paint.png"));
    assert_eq!(read.description.textures[0].problem, None);
}

/// A texture found nowhere is named beside the model all the same, so an image put there later is
/// drawn, and its description says it was not found.
#[test]
fn an_fbx_texture_found_nowhere_is_named_beside_the_model_and_said() {
    let root = folder("fbx-texture-missing");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx::default());

    let read = fbx::read(&source, None).unwrap();
    let texture = &read.description.textures[0];
    assert_eq!(texture.file.as_deref(), Some("paint.png"));
    assert!(texture.problem.as_deref().is_some_and(|why| why.contains("paint.png")), "{texture:?}");
}

/// An image an FBX carries inside it is imported beside its meshes, as a glTF's is; a TGA's too,
/// whose bytes say nothing of what they are.
#[test]
fn an_image_an_fbx_carries_is_imported_beside_its_meshes() {
    let mut tga = Vec::new();
    image::RgbaImage::from_pixel(4, 4, image::Rgba([200, 120, 40, 255]))
        .write_to(&mut std::io::Cursor::new(&mut tga), image::ImageFormat::Tga)
        .unwrap();
    for (name, bytes) in [("paint.png", PNG), ("paint.tga", tga.as_slice())] {
        let root = folder(&format!("fbx-carried-{name}"));
        let source = root.join("quad.fbx");
        write_fbx(&source, &Fbx { texture: name, carried: Some(bytes), ..Fbx::default() });

        let (made, _) = imported(&source, &ImportSettings::default());
        assert_eq!((made.textures, made.textures_refused), (1, 0), "{name}");
        assert!(crate::model::texture_of(&source.with_extension("abymesh"), "Texture0").is_file());
    }
}

/// An OBJ is a primitive for each material its `.mtl` names, each as the `.mtl` says: its color
/// and its texture, and how much is seen through it.
#[test]
fn an_obj_is_a_primitive_for_each_material_its_mtl_names() {
    let root = folder("obj-materials");
    let source = root.join("crate.obj");
    write_obj(&source);
    std::fs::write(root.join("wood.png"), b"an image").unwrap();

    let read = fbx::read(&source, None).unwrap();
    let described = &read.description;
    assert_eq!(described.nodes[0].name, "Crate");
    let primitives: Vec<(&str, &str, Option<usize>)> = described.meshes[0]
        .primitives
        .iter()
        .map(|primitive| (primitive.label.as_str(), primitive.name.as_str(), primitive.material))
        .collect();
    assert_eq!(
        primitives,
        [("Mesh0/Primitive0", "Crate.Wood", Some(0)), ("Mesh0/Primitive1", "Crate.Metal", Some(1))]
    );

    let (wood, metal) = (&described.materials[0], &described.materials[1]);
    near(wood.base_color[..3].try_into().unwrap(), [0.8, 0.5, 0.25]);
    assert_eq!((wood.alpha, wood.base_color_texture), (Alpha::Opaque, Some(0)));
    assert_eq!(described.textures[0].file.as_deref(), Some("wood.png"));
    assert_eq!(wood.normal_texture, Some(1));
    assert_eq!(described.textures[1].file.as_deref(), Some("normal.png"));
    assert_eq!(described.textures[1].settings.texture_type, ImportTextureType::NormalMap as u32);
    assert_eq!((metal.base_color, metal.alpha), ([0.5, 0.5, 0.5, 0.5], Alpha::Blend));
    assert_eq!((metal.emissive, metal.metallic), ([1.0, 0.5, 0.0], 1.0));
    assert_eq!(metal.base_color_texture, None);

    for primitive in &read.primitives {
        assert_eq!(primitive.mesh.count_vertices(), 3, "{}", primitive.label);
    }

    // And through the whole import, as a glTF goes: an OBJ is read by ufbx there too.
    let (made, _) = imported(&source, &ImportSettings::default());
    assert_eq!((made.meshes, made.triangles), (2, 2));
}

/// An OBJ whose `.mtl` is not there is imported all the same, each material it names white.
#[test]
fn an_obj_without_its_mtl_is_imported_white() {
    let root = folder("obj-no-mtl");
    let source = root.join("crate.obj");
    write_obj(&source);
    std::fs::remove_file(root.join("crate.mtl")).unwrap();

    let read = fbx::read(&source, None).unwrap();
    let materials: Vec<(Option<&str>, [f32; 4])> = read
        .description
        .materials
        .iter()
        .map(|material| (material.name.as_deref(), material.base_color))
        .collect();
    assert_eq!(materials, [(Some("Wood"), [1.0; 4]), (Some("Metal"), [1.0; 4])]);
    assert!(read.description.textures.is_empty());
}

/// An FBX goes through the import a glTF does: written as the engine's own file, its tangents
/// made, its axes turned and scaled as the settings say.
#[test]
fn an_fbx_imports_as_a_gltf_does() {
    let root = folder("fbx-import");
    let source = root.join("quad.fbx");
    write_fbx(&source, &Fbx::default());

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!((made.meshes, made.vertices, made.triangles), (1, 4, 2));
    let [(label, mesh)] = &meshes[..] else { panic!("one mesh") };
    assert_eq!(label, "Mesh0/Primitive0");
    assert!(mesh.attribute(Mesh::ATTRIBUTE_TANGENT).is_some(), "tangents made");

    let turned = ImportSettings {
        axes: ImportAxes::Convert as u32,
        scale: 2f32.to_bits(),
        ..ImportSettings::default()
    };
    let (_, meshes) = imported(&source, &turned);
    near(float3(&meshes[0].1, Mesh::ATTRIBUTE_POSITION)[2], [-2.0, 2.0, 0.0]);
}

/// A file ufbx cannot read is refused, naming the file, and nothing is written. (An OBJ is lines,
/// any it does not know skipped, so one of nothing it knows is a model of nothing.)
#[test]
fn a_file_ufbx_cannot_read_is_refused_naming_it() {
    let root = folder("fbx-refused");
    let source = root.join("notes.fbx");
    std::fs::write(&source, [0xff, 0xfe, 0x00, 0x01, 0x02]).unwrap();
    let artifact = source.with_extension("abymesh");

    match crate::model::import(
        &source,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    ) {
        Err(AbyssError::InvalidMesh(why)) => assert!(why.contains("notes.fbx"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
    assert!(!artifact.exists(), "and nothing written");
}

/// The images a model carries are written out as it carries them, named by their textures' labels:
/// a glTF's PNG as a PNG, an FBX's TGA as the PNG it is read as; a model that carries none writes
/// none.
#[test]
fn the_images_a_model_carries_are_written_out() {
    let root = folder("extract-images");
    let pyramid = root.join("pyramid.gltf");
    std::fs::write(&pyramid, super::PYRAMID).unwrap();
    let out = root.join("out-gltf");
    assert_eq!(crate::model::extract_images(None, &pyramid, &out).unwrap(), 1);
    let written = std::fs::read(out.join("Texture0.png")).unwrap();
    assert_eq!(image::guess_format(&written).unwrap(), image::ImageFormat::Png);

    let mut tga = Vec::new();
    image::RgbaImage::from_pixel(4, 4, image::Rgba([200, 120, 40, 255]))
        .write_to(&mut std::io::Cursor::new(&mut tga), image::ImageFormat::Tga)
        .unwrap();
    let quad = root.join("quad.fbx");
    write_fbx(&quad, &Fbx { texture: "paint.tga", carried: Some(&tga), ..Fbx::default() });
    let out = root.join("out-fbx");
    assert_eq!(crate::model::extract_images(None, &quad, &out).unwrap(), 1);
    assert!(out.join("Texture0.png").is_file(), "a TGA written out as the PNG it is read as");

    let obj = root.join("crate.obj");
    write_obj(&obj);
    assert_eq!(crate::model::extract_images(None, &obj, &root.join("out-obj")).unwrap(), 0);
}

/// An FBX texture's UV transform is its material's tiling and offset in the engine's UVs, whose V
/// runs down where the file's runs up: a scale is the tiling as it is, and a move along V is what
/// keeps the texture's top where the file has it. A turn is measured, which a material cannot hold.
#[test]
fn an_fbx_texture_transform_is_a_tiling_and_an_offset() {
    use crate::model::fbx::placement_of;
    use crate::model::scene::Placement;

    assert_eq!(placement_of([1.0, 0.0, 0.0, 0.0, 1.0, 0.0]), Placement::NONE);

    let moved = placement_of([2.0, 0.0, 0.5, 0.0, 3.0, 0.25]);
    assert_eq!((moved.tiling, moved.offset, moved.turn), ([2.0, 3.0], [0.5, -2.25], 0.0));

    // The file reads its texture at V' = 3V + 0.25, V up; the engine's V is 1 - V and its image's
    // read at 1 - V', so at each of its own V the two read the same texel.
    for v in [0.0_f32, 0.3, 0.8] {
        let file = 3.0 * (1.0 - v) + 0.25;
        let engine = moved.tiling[1] * v + moved.offset[1];
        assert!((engine - (1.0 - file)).abs() < 1e-5, "{v}: {engine} against {}", 1.0 - file);
    }

    let turned = placement_of([0.0, -1.0, 0.0, 1.0, 0.0, 0.0]);
    assert!((turned.turn - 90.0).abs() < 1e-4);
    assert_eq!(turned.tiling, [1.0, 1.0]);
}

/// Of a material's textures, the base color's place is its material's, or where it lays its
/// texture once, the first other's that does not; none moved is each laid once.
#[test]
fn a_materials_place_is_its_base_colors_first() {
    use crate::model::scene::Placement;

    let moved = |x: f32| Some(Placement { tiling: [x, x], offset: [0.0, 0.0], turn: 0.0 });
    assert_eq!(Placement::of("Stone", &[moved(4.0), moved(8.0)]).tiling, [4.0, 4.0]);
    assert_eq!(
        Placement::of("Stone", &[None, Some(Placement::NONE), moved(2.0)]).tiling,
        [2.0, 2.0]
    );
    assert_eq!(Placement::of("Stone", &[None, Some(Placement::NONE)]), Placement::NONE);
    assert_eq!(Placement::of("Stone", &[]), Placement::NONE);
}
