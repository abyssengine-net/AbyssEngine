//! The `.abymesh` file: an imported model's meshes, laid out as Bevy keeps them.
//!
//! # Layout
//!
//! Every number little-endian, as on every platform this engine builds for. An offset is from the
//! start of the file.
//!
//! | At | What |
//! | :-- | :-- |
//! | 0 | The header, 64 bytes: `ABYMESH\0`, this layout's version, the importer's, how many meshes and streams, where the mesh table, the stream table and the names are, and how long the names are |
//! | 64 | The mesh table, 128 bytes a mesh |
//! | | The stream table, 32 bytes a stream, each mesh's together |
//! | | The names: each mesh's label and name, then its blend shapes' names, UTF-8 |
//! | | The data, each stream, index buffer and blend shape block starting on a multiple of 16 |
//!
//! A mesh's row: where its label and name are in the names and how long each is; its topology;
//! its index size (none, 2 or 4 bytes); its vertex and index counts; its first stream and stream
//! count; the corners of its bounding box; where its indices are and how long they are; its blend
//! shape count, where their names are in the names and how long they are, each ended by a zero;
//! and where its blend shape block is and how long it is.
//!
//! A blend shape block is each shape's deltas as Bevy keeps them (bevy_mesh 0.20.1,
//! `src/morph.rs:136-183`, `MorphAttributes`): a vertex's position, normal and tangent deltas,
//! three `f32`s each followed by four padding bytes, every vertex of one shape before the next's;
//! read in one read into what Bevy holds.
//!
//! A stream's row: which of Bevy's attributes it is ([`Stream`]), its vertex format ([`Format`]),
//! and where its values are and how long they are.
//!
//! A stream is one attribute's values as Bevy keeps them, one array each (positions three `f32`s
//! per vertex, then normals, and so on) rather than interleaved: Bevy holds a mesh that way and
//! interleaves it itself on upload (bevy_mesh 0.20.1, `src/mesh.rs:1358-1385`), so reading one is
//! one read, from the file into the array Bevy keeps. A mesh is read without the rest of the
//! file, since its row says where each of its streams is. A stream names its format: Bevy's own
//! for each attribute, or four bytes for colors the model gave as bytes; another smaller one (a
//! normal in two bytes per component) can come the same way, without a new layout.

use std::io::{Read, Seek, SeekFrom};

use bevy_mesh::{Indices, Mesh, MeshVertexAttribute, PrimitiveTopology, VertexAttributeValues};

use crate::error::{AbyssError, AbyssResult};

/// What the file starts with.
pub(crate) const MAGIC: [u8; 8] = *b"ABYMESH\0";

/// The layout's version: a file of any other is refused, and imported again.
pub(crate) const VERSION: u32 = 1;

const HEADER: usize = 64;
const MESH_ROW: usize = 128;
/// How many bytes a vertex's change in a blend shape takes: Bevy's `MorphAttributes`.
const SHAPE_CHANGE: usize = size_of::<bevy_mesh::morph::MorphAttributes>();
const STREAM_ROW: usize = 32;
#[cfg(feature = "editor")]
const ALIGNED: usize = 16;

const _: () = assert!(
    cfg!(target_endian = "little"),
    "an .abymesh file is read as the bytes it is, which are little-endian"
);

/// Which of Bevy's attributes a stream holds, numbered as Bevy numbers them (bevy_mesh 0.20.1,
/// `src/mesh.rs:339-402`).
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub enum Stream {
    /// Where each vertex is.
    Position = 0,
    /// Which way it faces.
    Normal = 1,
    /// Where on a texture it is.
    Uv0 = 2,
    /// Where on a second texture, a lightmap's.
    Uv1 = 3,
    /// Which way along its surface a texture's U runs, and which way its V.
    Tangent = 4,
    /// Its color.
    Color = 5,
    /// How much each of four joints moves it.
    JointWeight = 6,
    /// Which four joints.
    JointIndex = 7,
}

impl Stream {
    const ALL: [Self; 8] = [
        Self::Position,
        Self::Normal,
        Self::Uv0,
        Self::Uv1,
        Self::Tangent,
        Self::Color,
        Self::JointWeight,
        Self::JointIndex,
    ];

    /// Bevy's attribute.
    pub fn attribute(self) -> MeshVertexAttribute {
        match self {
            Self::Position => Mesh::ATTRIBUTE_POSITION,
            Self::Normal => Mesh::ATTRIBUTE_NORMAL,
            Self::Uv0 => Mesh::ATTRIBUTE_UV_0,
            Self::Uv1 => Mesh::ATTRIBUTE_UV_1,
            Self::Tangent => Mesh::ATTRIBUTE_TANGENT,
            Self::Color => Mesh::ATTRIBUTE_COLOR,
            Self::JointWeight => Mesh::ATTRIBUTE_JOINT_WEIGHT,
            Self::JointIndex => Mesh::ATTRIBUTE_JOINT_INDEX,
        }
    }

    /// The stream an attribute is, or none for one Bevy does not name.
    pub fn of(attribute: &MeshVertexAttribute) -> Option<Self> {
        Self::ALL.into_iter().find(|stream| stream.attribute().id == attribute.id)
    }

    fn from_u32(value: u32) -> Option<Self> {
        Self::ALL.into_iter().find(|stream| *stream as u32 == value)
    }

    /// What the inspector calls it.
    pub fn name(self) -> &'static str {
        match self {
            Self::Position => "position",
            Self::Normal => "normal",
            Self::Uv0 => "UV0",
            Self::Uv1 => "UV1",
            Self::Tangent => "tangent",
            Self::Color => "color",
            Self::JointWeight => "joint weights",
            Self::JointIndex => "joints",
        }
    }
}

/// How each of a stream's values is kept: the formats Bevy's own attributes have, and bytes for
/// colors.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Format {
    /// Two `f32`s.
    Float32x2 = 1,
    /// Three `f32`s.
    Float32x3 = 2,
    /// Four `f32`s.
    Float32x4 = 3,
    /// Four `u16`s.
    Uint16x4 = 4,
    /// Four bytes, each a fraction of 255: colors the model gave as bytes, kept so
    /// ([`crate::asset::MESH_COLOR_BYTES`]).
    Unorm8x4 = 5,
}

impl Format {
    #[cfg(feature = "editor")]
    fn of(values: &VertexAttributeValues) -> Option<Self> {
        match values {
            VertexAttributeValues::Float32x2(_) => Some(Self::Float32x2),
            VertexAttributeValues::Float32x3(_) => Some(Self::Float32x3),
            VertexAttributeValues::Float32x4(_) => Some(Self::Float32x4),
            VertexAttributeValues::Uint16x4(_) => Some(Self::Uint16x4),
            VertexAttributeValues::Unorm8x4(_) => Some(Self::Unorm8x4),
            _ => None,
        }
    }

    fn from_u32(value: u32) -> Option<Self> {
        [Self::Float32x2, Self::Float32x3, Self::Float32x4, Self::Uint16x4, Self::Unorm8x4]
            .into_iter()
            .find(|format| *format as u32 == value)
    }

    /// How many bytes a vertex's value takes.
    fn size(self) -> usize {
        match self {
            Self::Unorm8x4 => 4,
            Self::Float32x2 | Self::Uint16x4 => 8,
            Self::Float32x3 => 12,
            Self::Float32x4 => 16,
        }
    }

    /// `count` values read straight into the array Bevy keeps them in.
    fn read(self, from: &mut impl Read, count: usize) -> std::io::Result<VertexAttributeValues> {
        Ok(match self {
            Self::Float32x2 => VertexAttributeValues::Float32x2(read(from, count)?),
            Self::Float32x3 => VertexAttributeValues::Float32x3(read(from, count)?),
            Self::Float32x4 => VertexAttributeValues::Float32x4(read(from, count)?),
            Self::Uint16x4 => VertexAttributeValues::Uint16x4(read(from, count)?),
            Self::Unorm8x4 => VertexAttributeValues::Unorm8x4(read(from, count)?),
        })
    }
}

/// `count` values of `T`, read into an array of them: the one copy, from the file to where they
/// are kept.
fn read<T: bytemuck::Pod>(from: &mut impl Read, count: usize) -> std::io::Result<Vec<T>> {
    let mut values = vec![T::zeroed(); count];
    from.read_exact(bytemuck::cast_slice_mut(&mut values))?;
    Ok(values)
}

/// A topology as the file numbers it.
#[cfg(feature = "editor")]
fn topology_number(topology: PrimitiveTopology) -> u32 {
    match topology {
        PrimitiveTopology::PointList => 0,
        PrimitiveTopology::LineList => 1,
        PrimitiveTopology::LineStrip => 2,
        PrimitiveTopology::TriangleList => 3,
        PrimitiveTopology::TriangleStrip => 4,
    }
}

fn topology_of(number: u32) -> Option<PrimitiveTopology> {
    Some(match number {
        0 => PrimitiveTopology::PointList,
        1 => PrimitiveTopology::LineList,
        2 => PrimitiveTopology::LineStrip,
        3 => PrimitiveTopology::TriangleList,
        4 => PrimitiveTopology::TriangleStrip,
        _ => return None,
    })
}

/// One mesh to write: its label in the model, the name the file gave it, the mesh, and its blend
/// shapes' changes and names.
#[cfg(feature = "editor")]
pub(crate) struct Written<'a> {
    pub label: &'a str,
    pub name: &'a str,
    pub mesh: &'a Mesh,
    pub shapes: &'a super::source::Shapes,
    pub shape_names: Vec<&'a str>,
}

/// One mesh of a file, as its tables describe it.
#[derive(Debug, Clone, PartialEq)]
pub struct Row {
    /// Its label in the model: `Mesh0/Primitive0`, as Bevy's glTF loader labels it.
    pub label: String,
    /// The name the file gave the mesh it is part of, or nothing.
    pub name: String,
    /// What its vertices make.
    pub topology: PrimitiveTopology,
    /// How many bytes an index takes: 2, 4, or none for a mesh with no indices.
    pub index_bytes: u32,
    /// How many vertices it has.
    pub vertices: u32,
    /// How many indices it has.
    pub indices: u32,
    /// The corner of its bounding box with the smallest coordinates.
    pub min: [f32; 3],
    /// The corner with the largest.
    pub max: [f32; 3],
    /// Its streams, in the order they are kept.
    pub streams: Vec<StreamRow>,
    /// Its blend shapes' names, in their order; none where it has none.
    pub shapes: Vec<String>,
    index_at: usize,
    index_len: usize,
    shapes_at: usize,
    shapes_len: usize,
}

/// One stream of a mesh, as the stream table describes it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct StreamRow {
    /// Which attribute it is.
    pub stream: Stream,
    /// How each value is kept.
    pub format: Format,
    at: usize,
    len: usize,
}

impl Row {
    /// How many bytes its streams, indices and blend shapes take.
    pub fn bytes(&self) -> u64 {
        (self.streams.iter().map(|stream| stream.len).sum::<usize>()
            + self.index_len
            + self.shapes_len) as u64
    }
}

/// Writes `meshes` as an `.abymesh` file made by importer `importer`.
///
/// # Errors
///
/// [`AbyssError::InvalidMesh`] for a mesh holding an attribute Bevy does not name or a value in a
/// format this layout does not keep, or one without positions.
#[cfg(feature = "editor")]
pub(crate) fn write(importer: u32, meshes: &[Written<'_>]) -> AbyssResult<Vec<u8>> {
    struct Planned<'a> {
        streams: Vec<(Stream, Format, &'a [u8])>,
        indices: &'a [u8],
        index_bytes: u32,
        index_count: u32,
        min: [f32; 3],
        max: [f32; 3],
    }

    let mut planned = Vec::with_capacity(meshes.len());
    for written in meshes {
        let mut streams = Vec::new();
        for (attribute, values) in written.mesh.attributes() {
            let Some(stream) = Stream::of(attribute) else {
                return Err(AbyssError::InvalidMesh(format!(
                    "{} has an attribute an imported mesh does not keep: {}",
                    written.label, attribute.name
                )));
            };
            let Some(format) = Format::of(values) else {
                return Err(AbyssError::InvalidMesh(format!(
                    "{}'s {} is in a format an imported mesh does not keep",
                    written.label,
                    stream.name()
                )));
            };
            streams.push((stream, format, values.get_bytes()));
        }
        streams.sort_by_key(|(stream, ..)| *stream);

        let Some(VertexAttributeValues::Float32x3(positions)) =
            written.mesh.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            return Err(AbyssError::InvalidMesh(format!("{} has no positions", written.label)));
        };
        let (min, max) = bounds(positions);

        let (indices, index_bytes, index_count): (&[u8], u32, u32) = match written.mesh.indices() {
            None => (&[], 0, 0),
            Some(Indices::U16(values)) => (bytemuck::cast_slice(values), 2, values.len() as u32),
            Some(Indices::U32(values)) => (bytemuck::cast_slice(values), 4, values.len() as u32),
        };

        if written.shapes.changes.len() != written.shapes.count * written.mesh.count_vertices()
            || written.shape_names.len() != written.shapes.count
        {
            return Err(AbyssError::InvalidMesh(format!(
                "{}'s blend shapes do not change each of its vertices",
                written.label
            )));
        }

        planned.push(Planned { streams, indices, index_bytes, index_count, min, max });
    }

    let stream_count: usize = planned.iter().map(|mesh| mesh.streams.len()).sum();
    let shape_names = |written: &Written<'_>| -> Vec<u8> {
        written.shape_names.iter().flat_map(|name| name.bytes().chain([0])).collect()
    };
    let names: Vec<u8> = meshes
        .iter()
        .flat_map(|written| {
            written.label.bytes().chain(written.name.bytes()).chain(shape_names(written))
        })
        .collect();

    let meshes_at = HEADER;
    let streams_at = meshes_at + meshes.len() * MESH_ROW;
    let names_at = streams_at + stream_count * STREAM_ROW;
    let mut data_at = (names_at + names.len()).next_multiple_of(ALIGNED);

    // Where each stream and index buffer goes, worked out before anything is written.
    let mut places = Vec::with_capacity(planned.len());
    for mesh in &planned {
        let mut streams = Vec::with_capacity(mesh.streams.len());
        for (_, _, bytes) in &mesh.streams {
            streams.push(data_at);
            data_at = (data_at + bytes.len()).next_multiple_of(ALIGNED);
        }
        let indices = data_at;
        data_at = (data_at + mesh.indices.len()).next_multiple_of(ALIGNED);
        places.push((streams, indices, 0));
    }
    for ((written, place), _) in meshes.iter().zip(&mut places).zip(&planned) {
        let bytes = written.shapes.changes.len() * SHAPE_CHANGE;
        if bytes > 0 {
            place.2 = data_at;
            data_at = (data_at + bytes).next_multiple_of(ALIGNED);
        }
    }

    let mut file = vec![0u8; data_at];
    file[0..8].copy_from_slice(&MAGIC);
    put_u32(&mut file, 8, VERSION);
    put_u32(&mut file, 12, importer);
    put_u32(&mut file, 16, meshes.len() as u32);
    put_u32(&mut file, 20, stream_count as u32);
    put_u64(&mut file, 24, meshes_at as u64);
    put_u64(&mut file, 32, streams_at as u64);
    put_u64(&mut file, 40, names_at as u64);
    put_u32(&mut file, 48, names.len() as u32);
    file[names_at..names_at + names.len()].copy_from_slice(&names);

    let mut name_at = 0usize;
    let mut first_stream = 0usize;
    for (index, ((written, mesh), (stream_places, index_place, shapes_place))) in
        meshes.iter().zip(&planned).zip(&places).enumerate()
    {
        let row = meshes_at + index * MESH_ROW;
        put_u32(&mut file, row, name_at as u32);
        put_u32(&mut file, row + 4, written.label.len() as u32);
        name_at += written.label.len();
        put_u32(&mut file, row + 8, name_at as u32);
        put_u32(&mut file, row + 12, written.name.len() as u32);
        name_at += written.name.len();
        put_u32(&mut file, row + 16, topology_number(written.mesh.primitive_topology()));
        put_u32(&mut file, row + 20, mesh.index_bytes);
        put_u32(&mut file, row + 24, written.mesh.count_vertices() as u32);
        put_u32(&mut file, row + 28, mesh.index_count);
        put_u32(&mut file, row + 32, first_stream as u32);
        put_u32(&mut file, row + 36, mesh.streams.len() as u32);
        for (axis, value) in mesh.min.iter().chain(&mesh.max).enumerate() {
            put_u32(&mut file, row + 40 + axis * 4, value.to_bits());
        }
        put_u64(&mut file, row + 64, *index_place as u64);
        put_u64(&mut file, row + 72, mesh.indices.len() as u64);
        file[*index_place..*index_place + mesh.indices.len()].copy_from_slice(mesh.indices);

        let names_of_shapes = shape_names(written);
        put_u32(&mut file, row + 80, written.shapes.count as u32);
        put_u32(&mut file, row + 84, name_at as u32);
        put_u32(&mut file, row + 88, names_of_shapes.len() as u32);
        name_at += names_of_shapes.len();
        let changes: &[u8] = bytemuck::cast_slice(&written.shapes.changes);
        put_u64(&mut file, row + 96, *shapes_place as u64);
        put_u64(&mut file, row + 104, changes.len() as u64);
        file[*shapes_place..*shapes_place + changes.len()].copy_from_slice(changes);

        for ((stream, format, bytes), at) in mesh.streams.iter().zip(stream_places) {
            let stream_row = streams_at + first_stream * STREAM_ROW;
            put_u32(&mut file, stream_row, *stream as u32);
            put_u32(&mut file, stream_row + 8, *format as u32);
            put_u64(&mut file, stream_row + 16, *at as u64);
            put_u64(&mut file, stream_row + 24, bytes.len() as u64);
            file[*at..*at + bytes.len()].copy_from_slice(bytes);
            first_stream += 1;
        }
    }

    Ok(file)
}

/// The smallest and largest of each coordinate, or zeros for no positions.
#[cfg(feature = "editor")]
pub(crate) fn bounds(positions: &[[f32; 3]]) -> ([f32; 3], [f32; 3]) {
    if positions.is_empty() {
        return ([0.0; 3], [0.0; 3]);
    }

    positions.iter().fold(([f32::MAX; 3], [f32::MIN; 3]), |(min, max), position| {
        (
            [min[0].min(position[0]), min[1].min(position[1]), min[2].min(position[2])],
            [max[0].max(position[0]), max[1].max(position[1]), max[2].max(position[2])],
        )
    })
}

/// A file's tables: what is in it, without its data.
#[derive(Debug, Clone, PartialEq)]
pub struct Contents {
    /// The importer that made it.
    pub importer: u32,
    /// Its meshes, in the order they were written.
    pub meshes: Vec<Row>,
}

impl Contents {
    /// What the file holds as the inspector lists it, as JSON: `{"importer", "meshes"}`, each mesh
    /// `{"label", "name", "topology", "vertices", "indices", "indexBytes", "streams", "bytes",
    /// "min", "max", "shapes"}`, its topology and streams in the words the inspector writes, and
    /// its blend shapes by name, one for each shape however many of Bevy's targets draw it.
    pub fn to_json(&self) -> String {
        let meshes: Vec<serde_json::Value> = self
            .meshes
            .iter()
            .map(|row| {
                serde_json::json!({
                    "label": row.label,
                    "name": row.name,
                    "topology": match row.topology {
                        PrimitiveTopology::PointList => "points",
                        PrimitiveTopology::LineList => "lines",
                        PrimitiveTopology::LineStrip => "line strip",
                        PrimitiveTopology::TriangleList => "triangles",
                        PrimitiveTopology::TriangleStrip => "triangle strip",
                    },
                    "vertices": row.vertices,
                    "indices": row.indices,
                    "indexBytes": row.index_bytes,
                    "streams": row.streams.iter().map(|kept| kept.stream.name()).collect::<Vec<_>>(),
                    "bytes": row.bytes(),
                    "min": row.min,
                    "max": row.max,
                    "shapes": crate::shapes::Targets(&row.shapes).names().collect::<Vec<_>>(),
                })
            })
            .collect();
        serde_json::json!({ "importer": self.importer, "meshes": meshes }).to_string()
    }

    /// How many bytes from the start of a file its tables and names end at, from its header; the
    /// most of the file [`Contents::read`] needs.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMesh`] for a header that is not one this build writes.
    pub fn tables_end(header: &[u8]) -> AbyssResult<usize> {
        if header.len() < HEADER || header[0..8] != MAGIC {
            return Err(AbyssError::InvalidMesh("not an .abymesh file".into()));
        }
        let version = get_u32(header, 8);
        if version != VERSION {
            return Err(AbyssError::InvalidMesh(format!(
                "an .abymesh file of layout {version}, which this build does not read: it reads {VERSION}"
            )));
        }

        let names_at = get_u64(header, 40) as usize;
        Ok(names_at.saturating_add(get_u32(header, 48) as usize))
    }

    /// A file's tables, from its start: all of it, or at least to [`Contents::tables_end`]. Each
    /// stream's and index buffer's place is checked against `length`, the whole file's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMesh`] for a file this build did not write, of another layout, or
    /// whose tables do not describe what it holds.
    pub fn read(start: &[u8], length: usize) -> AbyssResult<Self> {
        let end = Self::tables_end(start)?;
        let broken = |why: &str| AbyssError::InvalidMesh(format!("a broken .abymesh file: {why}"));
        if end > start.len() || end > length {
            return Err(broken("its names end past it"));
        }

        let importer = get_u32(start, 12);
        let mesh_count = get_u32(start, 16) as usize;
        let stream_count = get_u32(start, 20) as usize;
        let meshes_at = get_u64(start, 24) as usize;
        let streams_at = get_u64(start, 32) as usize;
        let names_at = get_u64(start, 40) as usize;
        let names = &start[names_at..end];

        let fits = |at: usize, count: usize, size: usize| {
            count
                .checked_mul(size)
                .and_then(|len| at.checked_add(len))
                .is_some_and(|stop| stop <= end)
        };
        if !fits(meshes_at, mesh_count, MESH_ROW) || !fits(streams_at, stream_count, STREAM_ROW) {
            return Err(broken("its tables run past its names"));
        }
        let inside = |at: usize, len: usize| at.checked_add(len).is_some_and(|stop| stop <= length);
        let text = |at: u32, len: u32| {
            let (at, len) = (at as usize, len as usize);
            names
                .get(at..at.saturating_add(len))
                .and_then(|bytes| std::str::from_utf8(bytes).ok())
                .map(str::to_owned)
                .ok_or_else(|| broken("a name outside its names"))
        };

        let mut meshes = Vec::with_capacity(mesh_count);
        for index in 0..mesh_count {
            let row = meshes_at + index * MESH_ROW;
            let label = text(get_u32(start, row), get_u32(start, row + 4))?;
            let name = text(get_u32(start, row + 8), get_u32(start, row + 12))?;
            let topology = topology_of(get_u32(start, row + 16))
                .ok_or_else(|| broken("a topology it does not name"))?;
            let index_bytes = get_u32(start, row + 20);
            let vertices = get_u32(start, row + 24);
            let indices = get_u32(start, row + 28);
            let first = get_u32(start, row + 32) as usize;
            let count = get_u32(start, row + 36) as usize;
            let corner = |at: usize| {
                [0, 1, 2].map(|axis| f32::from_bits(get_u32(start, row + at + axis * 4)))
            };
            let index_at = get_u64(start, row + 64) as usize;
            let index_len = get_u64(start, row + 72) as usize;
            let shape_count = get_u32(start, row + 80) as usize;
            let shapes: Vec<String> = text(get_u32(start, row + 84), get_u32(start, row + 88))?
                .split_terminator('\0')
                .map(str::to_owned)
                .collect();
            let shapes_at = get_u64(start, row + 96) as usize;
            let shapes_len = get_u64(start, row + 104) as usize;
            if shapes.len() != shape_count
                || shapes_len != shape_count * vertices as usize * SHAPE_CHANGE
            {
                return Err(broken(&format!("{label}'s blend shapes are not as long as it says")));
            }
            if !inside(shapes_at, shapes_len) {
                return Err(broken(&format!("{label}'s blend shapes run past its end")));
            }

            if !matches!(index_bytes, 0 | 2 | 4)
                || index_len != indices as usize * index_bytes as usize
            {
                return Err(broken(&format!("{label}'s indices are not as long as it says")));
            }
            if !inside(index_at, index_len) {
                return Err(broken(&format!("{label}'s indices run past its end")));
            }
            if first.checked_add(count).is_none_or(|stop| stop > stream_count) {
                return Err(broken(&format!("{label}'s streams are not in its stream table")));
            }

            let mut streams = Vec::with_capacity(count);
            for stream_index in first..first + count {
                let at = streams_at + stream_index * STREAM_ROW;
                let stream = Stream::from_u32(get_u32(start, at))
                    .ok_or_else(|| broken(&format!("{label} has a stream it does not name")))?;
                let format = Format::from_u32(get_u32(start, at + 8)).ok_or_else(|| {
                    broken(&format!("{label}'s {} is in a format it does not name", stream.name()))
                })?;
                let data_at = get_u64(start, at + 16) as usize;
                let len = get_u64(start, at + 24) as usize;

                if !format.holds(stream) {
                    return Err(broken(&format!(
                        "{label}'s {} is in a format it is not kept in",
                        stream.name()
                    )));
                }
                if len != vertices as usize * format.size() {
                    return Err(broken(&format!(
                        "{label}'s {} is not as long as its vertices",
                        stream.name()
                    )));
                }
                if !inside(data_at, len) {
                    return Err(broken(&format!("{label}'s {} runs past its end", stream.name())));
                }
                if streams.iter().any(|kept: &StreamRow| kept.stream == stream) {
                    return Err(broken(&format!("{label} has two {} streams", stream.name())));
                }
                streams.push(StreamRow { stream, format, at: data_at, len });
            }

            meshes.push(Row {
                label,
                name,
                topology,
                index_bytes,
                vertices,
                indices,
                min: corner(40),
                max: corner(52),
                streams,
                shapes,
                index_at,
                index_len,
                shapes_at,
                shapes_len,
            });
        }

        Ok(Self { importer, meshes })
    }
}

impl Format {
    /// Whether a stream is kept in this format: the one Bevy keeps it in (bevy_mesh 0.20.1,
    /// `src/mesh.rs:339-402`), or, for colors, bytes.
    fn holds(self, stream: Stream) -> bool {
        let bevys = match stream {
            Stream::Position | Stream::Normal => Self::Float32x3,
            Stream::Uv0 | Stream::Uv1 => Self::Float32x2,
            Stream::Tangent | Stream::Color | Stream::JointWeight => Self::Float32x4,
            Stream::JointIndex => Self::Uint16x4,
        };
        self == bevys || (stream == Stream::Color && self == Self::Unorm8x4)
    }
}

/// One mesh of a file, as Bevy keeps it: each stream read straight into the array Bevy holds, and
/// nothing else of the file read.
pub(crate) fn mesh(
    from: &mut (impl Read + Seek),
    row: &Row,
    usage: bevy_asset::RenderAssetUsages,
) -> std::io::Result<Mesh> {
    let mut mesh = Mesh::new(row.topology, usage);
    for stream in &row.streams {
        from.seek(SeekFrom::Start(stream.at as u64))?;
        let values = stream.format.read(from, row.vertices as usize)?;
        let attribute = match stream.format {
            Format::Unorm8x4 => crate::asset::MESH_COLOR_BYTES,
            _ => stream.stream.attribute(),
        };
        mesh.insert_attribute(attribute, values);
    }

    from.seek(SeekFrom::Start(row.index_at as u64))?;
    match row.index_bytes {
        2 => mesh.insert_indices(Indices::U16(read(from, row.indices as usize)?)),
        4 => mesh.insert_indices(Indices::U32(read(from, row.indices as usize)?)),
        _ => {}
    }

    if !row.shapes.is_empty() {
        from.seek(SeekFrom::Start(row.shapes_at as u64))?;
        let changes: Vec<bevy_mesh::morph::MorphAttributes> =
            read(from, row.shapes_len / SHAPE_CHANGE)?;
        mesh.try_set_morph_targets(changes).map_err(std::io::Error::other)?;
        mesh.set_morph_target_names(row.shapes.clone());
    }
    Ok(mesh)
}

#[cfg(feature = "editor")]
fn put_u32(file: &mut [u8], at: usize, value: u32) {
    file[at..at + 4].copy_from_slice(&value.to_le_bytes());
}

#[cfg(feature = "editor")]
fn put_u64(file: &mut [u8], at: usize, value: u64) {
    file[at..at + 8].copy_from_slice(&value.to_le_bytes());
}

fn get_u32(file: &[u8], at: usize) -> u32 {
    u32::from_le_bytes(file[at..at + 4].try_into().unwrap())
}

fn get_u64(file: &[u8], at: usize) -> u64 {
    u64::from_le_bytes(file[at..at + 8].try_into().unwrap())
}
