use super::write::COPY_PIECE;
use super::*;

/// A folder of this test's own, gone when it is.
struct Scratch(PathBuf);

impl Scratch {
    fn new(name: &str) -> Self {
        let path = std::env::temp_dir().join(format!("abyss-pack-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&path);
        std::fs::create_dir_all(&path).unwrap();
        Self(path)
    }

    fn file(&self, name: &str) -> PathBuf {
        self.0.join(name)
    }
}

impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = std::fs::remove_dir_all(&self.0);
    }
}

fn id(byte: u8) -> FileId {
    FileId([byte; 16])
}

/// A pack of three: a run of zeroes that compresses, noise that does not, and a model's texture
/// that needs its model.
fn written(path: &Path) -> PackWritten {
    written_with(path, Codec::Lz4)
}

/// The same pack, its entries compressed with `codec`.
fn written_with(path: &Path, codec: Codec) -> PackWritten {
    let mut state = 0x9E37_79B9_7F4A_7C15u64;
    let noise: Vec<u8> = (0..4096)
        .map(|_| {
            state = state
                .wrapping_mul(6_364_136_223_846_793_005)
                .wrapping_add(1_442_695_040_888_963_407);
            (state >> 56) as u8
        })
        .collect();

    let mut writer = PackWriter::create(path, codec).unwrap();
    writer.add(id(9), 0, EntryKind::Image, "textures/stone.png", &noise, &[]).unwrap();
    writer
        .add(
            id(3),
            2,
            EntryKind::Image,
            "models/pyramid.gltf#Textures/StoneTiles",
            &[1, 2, 3],
            &[id(3)],
        )
        .unwrap();
    writer.add(id(3), 0, EntryKind::Mesh, "models/pyramid.gltf", &[0; 10_000], &[]).unwrap();
    writer.finish().unwrap()
}

/// What a game's pack might hold as its `at`th entry: noise that does not compress, or words that
/// do, longer the later it is.
fn content(at: u8) -> Vec<u8> {
    let length = 1 + usize::from(at) * 997;
    let mut state = u64::from(at) + 1;
    (0..length)
        .map(|each| {
            state = state
                .wrapping_mul(6_364_136_223_846_793_005)
                .wrapping_add(1_442_695_040_888_963_407);
            if at.is_multiple_of(3) {
                (state >> 56) as u8
            } else {
                b"stone grass water "[each % 18]
            }
        })
        .collect()
}

/// Forty entries written with Zstd, `most` bytes of them waiting at most: most compressed, every
/// seventh kept as it is, and the file at `streamed` copied in among them.
fn written_on_threads(path: &Path, most: usize, streamed: &Path) -> Vec<u8> {
    let mut writer = PackWriter::create(path, Codec::Zstd).unwrap();
    writer.wait_at_most(most);
    for at in 0..40u8 {
        let name = format!("assets/{at}.bin");
        if at == 20 {
            writer.add_file(id(at), 0, EntryKind::Video, &name, streamed, &[]).unwrap();
        } else if at.is_multiple_of(7) {
            writer.add_stored(id(at), 0, EntryKind::Audio, &name, &content(at), &[]).unwrap();
        } else {
            writer.add(id(at), 0, EntryKind::Mesh, &name, &content(at), &[]).unwrap();
        }
    }
    writer.finish().unwrap();
    std::fs::read(path).unwrap()
}

/// Compressed on threads, a pack is written in the order its entries were added, so its bytes are
/// the same however the work was shared out and however long the writer waited for room; each
/// entry reads back as it went in.
#[test]
fn a_pack_compressed_on_threads_is_written_in_the_order_added() {
    let scratch = Scratch::new("threads");
    let streamed = scratch.file("clip.webm");
    std::fs::write(&streamed, content(20)).unwrap();

    let first = written_on_threads(&scratch.file(MAIN), usize::MAX, &streamed);
    let again = written_on_threads(&scratch.file("again.abypack"), usize::MAX, &streamed);
    let waited = written_on_threads(&scratch.file("waited.abypack"), 1, &streamed);
    assert!(first == again, "the same bytes each time");
    assert!(first == waited, "the same bytes when each entry waits for the one before");

    let pack = Pack::open(&scratch.file(MAIN)).unwrap();
    let mut placed: Vec<&Entry> = pack.entries().iter().collect();
    placed.sort_by_key(|entry| entry.offset);
    let order: Vec<u8> = placed.iter().map(|entry| entry.id.0[0]).collect();
    assert_eq!(order, (0..40).collect::<Vec<u8>>(), "written in the order added");

    for entry in pack.entries() {
        assert_eq!(pack.read(entry).unwrap(), content(entry.id.0[0]), "{}", entry.id.0[0]);
    }
    let codec = |at: u8| pack.find(id(at), 0).unwrap().codec;
    assert_eq!(
        (codec(1), codec(3), codec(7), codec(20)),
        (Codec::Zstd, Codec::Stored, Codec::Stored, Codec::Stored)
    );
}

/// What goes in comes back, found by its identity and part and by its path: compressed where that
/// is smaller and kept as it is where it is not, sorted, with what it needs.
#[test]
fn what_goes_in_comes_back_by_identity_and_by_path() {
    let scratch = Scratch::new("back");
    let path = scratch.file(MAIN);
    let made = written(&path);
    let pack = Pack::open(&path).unwrap();

    assert_eq!(made.entries, 3);
    assert_eq!(made.length, 4096 + 3 + 10_000);
    assert_eq!(made.stored, std::fs::metadata(&path).unwrap().len());

    let mesh = pack.find(id(3), 0).unwrap();
    assert_eq!((mesh.kind, mesh.codec), (EntryKind::Mesh, Codec::Lz4));
    assert!(mesh.stored < 200, "ten thousand zeroes kept in {}", mesh.stored);
    assert_eq!(pack.read(mesh).unwrap(), vec![0; 10_000]);

    let stone = pack.named("textures/stone.png").unwrap();
    assert_eq!((stone.id, stone.part, stone.codec), (id(9), 0, Codec::Stored));
    assert_eq!(pack.read(stone).unwrap().len(), 4096);

    let texture = pack.named("models/pyramid.gltf#Textures/StoneTiles").unwrap();
    assert_eq!(texture.dependencies, vec![id(3)]);
    assert_eq!(pack.read(texture).unwrap(), vec![1, 2, 3]);

    let order: Vec<_> = pack.entries().iter().map(|entry| (entry.id.0[0], entry.part)).collect();
    assert_eq!(order, vec![(3, 0), (3, 2), (9, 0)]);
    assert!(pack.find(id(3), 1).is_none());
    assert!(pack.named("textures/sand.png").is_none());
}

/// A pack written with Zstd holds the same and keeps less of what compresses; noise is kept as it
/// is either way, and a pack written to compress nothing keeps everything so.
#[test]
fn a_pack_written_with_zstd_holds_the_same_in_less() {
    let scratch = Scratch::new("zstd");
    let (fast, small, none) =
        (scratch.file("fast.abypack"), scratch.file(MAIN), scratch.file("none.abypack"));
    written_with(&fast, Codec::Lz4);
    let made = written_with(&small, Codec::Zstd);
    written_with(&none, Codec::Stored);
    let (fast, small, none) =
        (Pack::open(&fast).unwrap(), Pack::open(&small).unwrap(), Pack::open(&none).unwrap());

    assert_eq!(made.stored, std::fs::metadata(scratch.file(MAIN)).unwrap().len());
    let mesh = small.find(id(3), 0).unwrap();
    assert_eq!(mesh.codec, Codec::Zstd);
    assert!(mesh.stored < fast.find(id(3), 0).unwrap().stored, "Zstd keeps zeroes in less");
    assert_eq!(small.named("textures/stone.png").unwrap().codec, Codec::Stored);
    assert!(none.entries().iter().all(|entry| entry.codec == Codec::Stored));

    for entry in fast.entries() {
        let (id, part) = (entry.id, entry.part);
        let read = fast.read(entry).unwrap();
        assert_eq!(small.read(small.find(id, part).unwrap()).unwrap(), read);
        assert_eq!(none.read(none.find(id, part).unwrap()).unwrap(), read);
    }

    let unknown = PackWriter::create(&scratch.file("unknown.abypack"), Codec::Unknown(9));
    assert!(
        matches!(unknown, Err(AbyssError::InvalidPack(why)) if why.contains("9 is no codec")),
        "a codec no pack is written with is refused"
    );
}

/// Each byte is where the module's docs say: the header, the entries one after another from byte
/// 32, each row of the table, the dependencies and the names after it, and nothing more.
#[test]
fn every_byte_is_where_the_layout_says() {
    let scratch = Scratch::new("layout");
    let path = scratch.file(MAIN);
    let mut writer = PackWriter::create(&path, Codec::Stored).unwrap();
    writer.add(id(2), 7, EntryKind::Scene, "scenes/b.scene", b"BBBB", &[id(1), id(4)]).unwrap();
    writer.add(id(1), 0, EntryKind::Material, "materials/a.mat", b"AAA", &[]).unwrap();
    writer.finish().unwrap();
    let bytes = std::fs::read(&path).unwrap();
    let u16_at = |at: usize| u16::from_le_bytes(bytes[at..at + 2].try_into().unwrap());
    let u32_at = |at: usize| u32::from_le_bytes(bytes[at..at + 4].try_into().unwrap());
    let u64_at = |at: usize| u64::from_le_bytes(bytes[at..at + 8].try_into().unwrap());

    assert_eq!(&bytes[0..8], b"ABYPACK\0");
    assert_eq!((u32_at(8), u32_at(12), u32_at(16)), (VERSION, 2, 2));
    let names = "materials/a.matscenes/b.scene";
    assert_eq!((u32_at(20) as usize, u64_at(24)), (names.len(), 32 + 4 + 3));
    assert_eq!(&bytes[32..39], b"BBBBAAA", "as they were added, nothing between");

    // Sorted by identity: the material first.
    let (a, b) = (39, 39 + 76);
    assert_eq!(&bytes[a..a + 16], &[1; 16]);
    assert_eq!((u32_at(a + 16), bytes[a + 20], bytes[a + 21]), (0, EntryKind::Material as u8, 0));
    assert_eq!((u16_at(a + 22), u32_at(a + 24), u32_at(a + 28), u32_at(a + 32)), (15, 0, 0, 0));
    assert_eq!((u64_at(a + 36), u64_at(a + 44), u64_at(a + 52)), (36, 3, 3));
    assert_eq!(&bytes[a + 60..a + 76], &blake3::hash(b"AAA").as_bytes()[..16]);

    assert_eq!(&bytes[b..b + 16], &[2; 16]);
    assert_eq!((u32_at(b + 16), bytes[b + 20], bytes[b + 21]), (7, EntryKind::Scene as u8, 0));
    assert_eq!((u16_at(b + 22), u32_at(b + 24), u32_at(b + 28), u32_at(b + 32)), (14, 15, 0, 2));
    assert_eq!((u64_at(b + 36), u64_at(b + 44), u64_at(b + 52)), (32, 4, 4));

    let needed = b + 76;
    assert_eq!(&bytes[needed..needed + 16], &[1; 16]);
    assert_eq!(&bytes[needed + 16..needed + 32], &[4; 16]);
    assert_eq!(&bytes[needed + 32..], names.as_bytes(), "the names, and the end");

    let pack = Pack::open(&path).unwrap();
    assert_eq!(pack.named("scenes/b.scene").unwrap().dependencies, vec![id(1), id(4)]);
}

/// An entry of a kind this build does not know is left out, and the rest read; one kept by a codec
/// it does not know is there, and refused as it is read.
#[test]
fn an_unknown_kind_is_left_out_and_an_unknown_codec_refused_as_read() {
    let scratch = Scratch::new("unknown");
    let path = scratch.file(MAIN);
    written(&path);
    let bytes = std::fs::read(&path).unwrap();
    let table = u64::from_le_bytes(bytes[24..32].try_into().unwrap()) as usize;
    // Sorted by identity and part, the pyramid's mesh is the first row, its texture the second.
    let (mesh, texture) = (table, table + 76);

    let mut later = bytes.clone();
    later[mesh + 20] = 200;
    later[texture + 21] = 9;
    let changed = scratch.file("later.abypack");
    std::fs::write(&changed, &later).unwrap();

    let pack = Pack::open(&changed).unwrap();
    assert!(pack.find(id(3), 0).is_none(), "the mesh of a kind not known is left out");
    assert!(pack.named("models/pyramid.gltf").is_none());
    let stone = pack.named("textures/stone.png").unwrap();
    assert_eq!(pack.read(stone).unwrap().len(), 4096);

    let texture = pack.named("models/pyramid.gltf#Textures/StoneTiles").unwrap();
    assert_eq!(texture.codec, Codec::Unknown(9));
    let read = pack.read(texture);
    assert!(
        matches!(read, Err(AbyssError::InvalidPack(why)) if why.contains("codec 9")),
        "refused as it is read"
    );
}

/// One identity and part is one entry: a second is refused.
#[test]
fn an_entry_added_twice_is_refused() {
    let scratch = Scratch::new("twice");
    let mut writer = PackWriter::create(&scratch.file(MAIN), Codec::Lz4).unwrap();
    writer.add(id(1), 0, EntryKind::Scene, "scenes/orbit.scene", &[1], &[]).unwrap();

    let again = writer.add(id(1), 0, EntryKind::Scene, "scenes/orbit.scene", &[2], &[]);
    assert!(matches!(again, Err(AbyssError::InvalidPack(why)) if why.contains("has one already")));
}

/// A file added as it is - larger than a piece of the copy - comes back whole, never compressed,
/// though it would compress, its hash checked as any entry's is; a video's window is where its
/// bytes are, read in place a piece at a time and sought. A file that cannot be read, or an
/// identity and part added already, is refused.
#[test]
fn a_file_added_as_it_is_is_read_where_it_is() {
    let scratch = Scratch::new("file");
    let source = scratch.file("movie.mp4");
    let bytes: Vec<u8> = (0..COPY_PIECE * 2 + 1000).map(|at| (at / 7) as u8).collect();
    std::fs::write(&source, &bytes).unwrap();
    let path = scratch.file(MAIN);
    let mut writer = PackWriter::create(&path, Codec::Lz4).unwrap();
    writer.add(id(1), 0, EntryKind::Scene, "scenes/first.scene", &[1, 2, 3], &[]).unwrap();
    writer.add_file(id(2), 0, EntryKind::Video, "videos/movie.mp4", &source, &[]).unwrap();
    let again = writer.add_file(id(2), 0, EntryKind::Video, "videos/movie.mp4", &source, &[]);
    assert!(matches!(again, Err(AbyssError::InvalidPack(why)) if why.contains("has one already")));
    let missing = writer.add_file(id(3), 0, EntryKind::Video, "x.mp4", &scratch.file("x.mp4"), &[]);
    assert!(
        matches!(missing, Err(AbyssError::InvalidPack(why)) if why.contains("could not be read"))
    );
    assert_eq!(writer.finish().unwrap().length, 3 + bytes.len() as u64);

    let pack = Arc::new(Pack::open(&path).unwrap());
    let video = pack.named("videos/movie.mp4").unwrap().clone();
    assert_eq!(
        (video.codec, video.length, video.offset),
        (Codec::Stored, bytes.len() as u64, 32 + 3)
    );
    assert_eq!(pack.read(&video).unwrap(), bytes);
    assert!(pack.video_window(pack.named("scenes/first.scene").unwrap()).is_none());

    let (start, length) = pack.video_window(&video).unwrap();
    let mut window = PackWindow::new(pack, start, length);
    let mut read = Vec::new();
    std::io::Read::read_to_end(&mut window, &mut read).unwrap();
    assert_eq!(read, bytes);
    window.seek(SeekFrom::End(-1000)).unwrap();
    let mut tail = [0; 1000];
    std::io::Read::read_exact(&mut window, &mut tail).unwrap();
    assert_eq!(tail, bytes[bytes.len() - 1000..]);
    assert!(window.seek(SeekFrom::Current(-(length as i64) - 1)).is_err());
}

/// A pack mounted over another answers first, for what both hold, and the one under it for the rest.
#[test]
fn a_pack_mounted_over_another_answers_first() {
    let scratch = Scratch::new("over");
    written(&scratch.file(MAIN));

    let patch = scratch.file("patch.abypack");
    let mut writer = PackWriter::create(&patch, Codec::Lz4).unwrap();
    writer.add(id(9), 0, EntryKind::Image, "textures/stone.png", &[4, 5], &[]).unwrap();
    writer.finish().unwrap();

    let mut packs = Packs::default();
    assert!(packs.is_empty());
    packs.mount(Pack::open(&scratch.file(MAIN)).unwrap());
    packs.mount(Pack::open(&patch).unwrap());

    let (pack, stone) = packs.find(id(9), 0).unwrap();
    assert_eq!((pack.path(), pack.read(stone).unwrap()), (patch.as_path(), vec![4, 5]));
    assert_eq!(packs.named("textures/stone.png").unwrap().0.path(), patch);
    assert_eq!(packs.named("models/pyramid.gltf").unwrap().0.path(), scratch.file(MAIN));

    // Read by its path, as what it is and as nothing else.
    assert_eq!(packs.read("textures/stone.png", EntryKind::Image).unwrap(), Some(vec![4, 5]));
    assert_eq!(packs.read("textures/stone.png", EntryKind::Mesh).unwrap(), None);
    assert_eq!(packs.read("textures/sand.png", EntryKind::Image).unwrap(), None);
}

/// An image entry gives back the six settings it is read with, a byte each, and its KTX2 after
/// them, and nothing of what shaped the KTX2 as it was imported; a clip its load type in a byte; a
/// variant its GPU and switches in three bytes and theirs, and its SPIR-V after them. One cut short
/// is refused, and so is a setting no byte holds.
#[test]
fn an_image_keeps_its_settings_and_a_variant_its_switches() {
    let settings = ImportSettings {
        axes: 1,
        color: 2,
        filter: 3,
        wrap: 1,
        mipmaps: 2,
        mip_filter: 2,
        max_size: 512,
        aniso: 16,
        texture_type: 4,
        compression: 3,
        wrap_v: 3,
        ..ImportSettings::NOTHING_SAID
    };
    let image = image_entry(settings, &[0xAB, 0xCD]).unwrap();
    assert_eq!(image, [2, 4, 3, 1, 16, 3, 0xAB, 0xCD]);
    let read = ImportSettings {
        color: 2,
        texture_type: 4,
        filter: 3,
        wrap: 1,
        aniso: 16,
        wrap_v: 3,
        ..ImportSettings::NOTHING_SAID
    };
    assert_eq!(image_of("textures/stone.png", &image).unwrap(), (read, &[0xAB, 0xCD][..]));
    assert!(image_of("textures/stone.png", &image[..IMAGE_SETTINGS - 1]).is_err());
    let wide = ImportSettings { aniso: 256, ..settings };
    assert!(
        matches!(image_entry(wide, &[]), Err(AbyssError::InvalidPack(why)) if why.contains("anisotropy"))
    );

    let streamed =
        crate::audio::AudioSettings::with_load_type(crate::audio::AudioLoadType::Streaming);
    let clip = audio_entry(streamed, b"RIFF").unwrap();
    assert_eq!(clip, [streamed.load_type as u8, b'R', b'I', b'F', b'F']);
    assert_eq!(audio_of("sounds/rain.wav", &clip).unwrap(), (streamed, &b"RIFF"[..]));
    assert!(audio_of("sounds/rain.wav", &[]).is_err());

    let variant =
        variant_entry(Target::WebGl2, "MATERIAL_BIND_GROUP=3u WARM", &[1, 2, 3, 4]).unwrap();
    assert_eq!(&variant[..3], &[Target::WebGl2 as u8, 27, 0]);
    assert_eq!(
        variant_of("shaders/glow.wgsl#1", &variant).unwrap(),
        (Target::WebGl2, "MATERIAL_BIND_GROUP=3u WARM", &[1, 2, 3, 4][..])
    );
    assert!(variant_of("shaders/glow.wgsl#1", &variant[..10]).is_err());
    let mut nowhere = variant.clone();
    nowhere[0] = 9;
    assert!(variant_of("shaders/glow.wgsl#1", &nowhere).is_err(), "no GPU the engine has");
    assert!(variant_entry(Target::Native, &"X".repeat(65_536), &[]).is_err());
}

/// What is not a pack this build reads is refused, saying why: another file, another version, one
/// cut short, and an entry whose bytes are not what it says.
/// An alias names the entry it stands for, as the file a package's importer reads is named for the
/// first thing its import made; one standing for nothing, or for another alias, names nothing.
#[test]
fn an_alias_names_the_entry_it_stands_for() {
    let scratch = Scratch::new("alias");
    let path = scratch.file(MAIN);
    let mut writer = PackWriter::create(&path, Codec::Lz4).unwrap();
    writer.add(id(1), 0, EntryKind::Alias, "art/hero.ase", b"art/hero.ase#Idle", &[]).unwrap();
    writer.add(id(1), 1, EntryKind::Image, "art/hero.ase#Idle", b"idle", &[]).unwrap();
    writer.add(id(1), 2, EntryKind::Image, "art/hero.ase#Run", b"run", &[]).unwrap();
    writer.add(id(2), 0, EntryKind::Alias, "art/gone.ase", b"art/gone.ase#Idle", &[]).unwrap();
    writer.add(id(3), 0, EntryKind::Alias, "art/twice.ase", b"art/hero.ase", &[]).unwrap();
    writer.finish().unwrap();

    let pack = Pack::open(&path).unwrap();
    let own = pack.named("art/hero.ase").expect("the file names its first");
    assert_eq!((own.kind, own.part, own.name.as_str()), (EntryKind::Image, 1, "art/hero.ase#Idle"));
    assert_eq!(pack.read(own).unwrap(), b"idle");
    assert_eq!(pack.named("art/hero.ase#Run").map(|entry| entry.part), Some(2));
    assert!(pack.named("art/gone.ase").is_none());
    assert!(pack.named("art/twice.ase").is_none());

    let mut packs = Packs::default();
    packs.mount(pack);
    assert_eq!(
        packs.read("art/hero.ase", EntryKind::Image).unwrap().as_deref(),
        Some(&b"idle"[..])
    );
}

#[test]
fn what_is_not_a_pack_is_refused() {
    let scratch = Scratch::new("refused");
    let path = scratch.file(MAIN);
    written(&path);
    let bytes = std::fs::read(&path).unwrap();

    let refused = |bytes: &[u8]| {
        let broken = scratch.file("broken.abypack");
        std::fs::write(&broken, bytes).unwrap();
        match Pack::open(&broken) {
            Err(AbyssError::InvalidPack(why)) => why,
            Err(other) => panic!("refused as {other:?}"),
            Ok(_) => panic!("opened"),
        }
    };

    assert!(
        refused(b"{ \"abyssScene\": 9 }                                                    ")
            .contains("ABYPACK")
    );

    let mut later = bytes.clone();
    later[8..12].copy_from_slice(&(VERSION + 1).to_le_bytes());
    assert!(refused(&later).contains(&format!("version {}", VERSION + 1)));

    assert!(refused(&bytes[..bytes.len() - 1]).contains("runs past its end"));

    // Its magic wrong past the first four letters.
    let mut other = bytes.clone();
    other[5] = b'X';
    assert!(refused(&other).contains("ABYPACK"));

    // More names than the file holds.
    let mut longer = bytes.clone();
    longer[20..24].copy_from_slice(&u32::MAX.to_le_bytes());
    assert!(refused(&longer).contains("runs past its end"));

    // The first entry's bytes said to start where the table does.
    let table = u64::from_le_bytes(bytes[24..32].try_into().unwrap());
    let mut outside = bytes.clone();
    let row = table as usize;
    outside[row + 36..row + 44].copy_from_slice(&table.to_le_bytes());
    assert!(refused(&outside).contains("bytes are not inside it"));

    // The first entry said to need more dependencies than there are.
    let mut needy = bytes.clone();
    needy[row + 32..row + 36].copy_from_slice(&5u32.to_le_bytes());
    assert!(refused(&needy).contains("dependencies it does not list"));

    // The first entry's name said to run past the names.
    let mut unnamed = bytes.clone();
    unnamed[row + 22..row + 24].copy_from_slice(&u16::MAX.to_le_bytes());
    assert!(refused(&unnamed).contains("name is not inside it"));

    // The stone's first byte, which is kept as it is.
    let pack = Pack::open(&path).unwrap();
    let at = pack.named("textures/stone.png").unwrap().offset as usize;
    let mut bent = bytes.clone();
    bent[at] ^= 0xFF;
    let broken = scratch.file("bent.abypack");
    std::fs::write(&broken, &bent).unwrap();
    let opened = Pack::open(&broken).unwrap();
    let read = opened.read(opened.named("textures/stone.png").unwrap());
    assert!(
        matches!(read, Err(AbyssError::InvalidPack(why)) if why.contains("is not what the pack says"))
    );
}

/// A zip archive of `entries`, each its name, its bytes and how it is kept (0 as it is, 8
/// deflated, though its bytes are kept as given), each local header with three bytes of padding
/// after its name, as zipalign pads an APK's.
fn zipped(entries: &[(&str, &[u8], u16)]) -> Vec<u8> {
    let mut out = Vec::new();
    let mut central = Vec::new();
    for &(name, bytes, method) in entries {
        let local_at = out.len() as u32;
        let size = bytes.len() as u32;
        out.extend(0x0403_4b50u32.to_le_bytes());
        out.extend(20u16.to_le_bytes());
        out.extend(0u16.to_le_bytes());
        out.extend(method.to_le_bytes());
        out.extend([0; 8]);
        out.extend(size.to_le_bytes());
        out.extend(size.to_le_bytes());
        out.extend((name.len() as u16).to_le_bytes());
        out.extend(3u16.to_le_bytes());
        out.extend(name.as_bytes());
        out.extend([0; 3]);
        out.extend(bytes);

        central.extend(0x0201_4b50u32.to_le_bytes());
        central.extend(20u16.to_le_bytes());
        central.extend(20u16.to_le_bytes());
        central.extend(0u16.to_le_bytes());
        central.extend(method.to_le_bytes());
        central.extend([0; 8]);
        central.extend(size.to_le_bytes());
        central.extend(size.to_le_bytes());
        central.extend((name.len() as u16).to_le_bytes());
        central.extend([0; 12]);
        central.extend(local_at.to_le_bytes());
        central.extend(name.as_bytes());
    }
    let central_at = out.len() as u32;
    let central_length = central.len() as u32;
    out.extend(central);
    out.extend(0x0605_4b50u32.to_le_bytes());
    out.extend([0; 4]);
    out.extend((entries.len() as u16).to_le_bytes());
    out.extend((entries.len() as u16).to_le_bytes());
    out.extend(central_length.to_le_bytes());
    out.extend(central_at.to_le_bytes());
    out.extend(0u16.to_le_bytes());
    out
}

/// A pack kept as it is in a zip archive, as an Android game's APK keeps it, is opened where it
/// lies by `<archive>!/<path>` and read as one of its own; one compressed there, or not there, is
/// refused.
#[test]
fn a_pack_in_an_archive_is_read_where_it_lies() {
    let scratch = Scratch::new("archived");
    written(&scratch.file(MAIN));
    let pack = std::fs::read(scratch.file(MAIN)).unwrap();
    let archive = scratch.file("game.apk");
    std::fs::write(
        &archive,
        zipped(&[
            ("AndroidManifest.xml", b"<manifest/>", 0),
            ("assets/squeezed.abypack", &pack, 8),
            ("assets/game.abypack", &pack, 0),
        ]),
    )
    .unwrap();

    let inside = |name: &str| PathBuf::from(format!("{}{IN_ARCHIVE}{name}", archive.display()));
    let opened = Pack::open(&inside("assets/game.abypack")).unwrap();
    let own = Pack::open(&scratch.file(MAIN)).unwrap();
    assert_eq!(opened.entries(), own.entries());
    let stone = own.find(id(9), 0).unwrap();
    let archived_stone = opened.find(id(9), 0).unwrap();
    assert_eq!(opened.read(archived_stone).unwrap(), own.read(stone).unwrap());

    for (name, said) in [
        ("assets/squeezed.abypack", "compressed in the archive"),
        ("assets/missing.abypack", "holds no assets/missing.abypack"),
    ] {
        let Err(AbyssError::InvalidPack(why)) = Pack::open(&inside(name)) else {
            panic!("{name} opened");
        };
        assert!(why.contains(said), "{name}: {why}");
    }
}
