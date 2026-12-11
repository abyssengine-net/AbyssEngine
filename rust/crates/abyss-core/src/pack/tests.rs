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
    let mut state = 0x9E37_79B9_7F4A_7C15u64;
    let noise: Vec<u8> = (0..4096)
        .map(|_| {
            state = state
                .wrapping_mul(6_364_136_223_846_793_005)
                .wrapping_add(1_442_695_040_888_963_407);
            (state >> 56) as u8
        })
        .collect();

    let mut writer = PackWriter::create(path, [7; 16]).unwrap();
    writer.add(id(9), 0, EntryKind::Image, "textures/stone.png", &noise, &[]).unwrap();
    writer
        .add(id(3), 2, EntryKind::Image, "models/pyramid.gltf#Texture0", &[1, 2, 3], &[id(3)])
        .unwrap();
    writer.add(id(3), 0, EntryKind::Mesh, "models/pyramid.gltf", &[0; 10_000], &[]).unwrap();
    writer.finish().unwrap()
}

/// What goes in comes back, found by its identity and part and by its path: compressed where that
/// is smaller and kept as it is where it is not, sorted, with what it needs and the pack's identity.
#[test]
fn what_goes_in_comes_back_by_identity_and_by_path() {
    let scratch = Scratch::new("back");
    let path = scratch.file(MAIN);
    let made = written(&path);
    let pack = Pack::open(&path).unwrap();

    assert_eq!(made.entries, 3);
    assert_eq!(made.length, 4096 + 3 + 10_000);
    assert_eq!(made.stored, std::fs::metadata(&path).unwrap().len());
    assert_eq!(pack.id(), [7; 16]);

    let mesh = pack.find(id(3), 0).unwrap();
    assert_eq!((mesh.kind, mesh.codec), (EntryKind::Mesh, Codec::Lz4));
    assert!(mesh.stored < 200, "ten thousand zeroes kept in {}", mesh.stored);
    assert_eq!(pack.read(mesh).unwrap(), vec![0; 10_000]);
    assert_eq!(mesh.offset % ALIGN, 0);

    let stone = pack.named("textures/stone.png").unwrap();
    assert_eq!((stone.id, stone.part, stone.codec), (id(9), 0, Codec::Stored));
    assert_eq!(pack.read(stone).unwrap().len(), 4096);

    let texture = pack.named("models/pyramid.gltf#Texture0").unwrap();
    assert_eq!(texture.dependencies, vec![id(3)]);
    assert_eq!(pack.read(texture).unwrap(), vec![1, 2, 3]);

    let order: Vec<_> = pack.entries().iter().map(|entry| (entry.id.0[0], entry.part)).collect();
    assert_eq!(order, vec![(3, 0), (3, 2), (9, 0)]);
    assert!(pack.find(id(3), 1).is_none());
    assert!(pack.named("textures/sand.png").is_none());
}

/// One identity and part is one entry: a second is refused.
#[test]
fn an_entry_added_twice_is_refused() {
    let scratch = Scratch::new("twice");
    let mut writer = PackWriter::create(&scratch.file(MAIN), [0; 16]).unwrap();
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
    let mut writer = PackWriter::create(&path, [5; 16]).unwrap();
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
        (video.codec, video.length, video.offset % ALIGN),
        (Codec::Stored, bytes.len() as u64, 0)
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
    let mut writer = PackWriter::create(&patch, [8; 16]).unwrap();
    writer.add(id(9), 0, EntryKind::Image, "textures/stone.png", &[4, 5], &[]).unwrap();
    writer.finish().unwrap();

    let mut packs = Packs::default();
    assert!(packs.is_empty());
    packs.mount(Pack::open(&scratch.file(MAIN)).unwrap());
    packs.mount(Pack::open(&patch).unwrap());

    let (pack, stone) = packs.find(id(9), 0).unwrap();
    assert_eq!((pack.id(), pack.read(stone).unwrap()), ([8; 16], vec![4, 5]));
    assert_eq!(packs.named("textures/stone.png").unwrap().0.id(), [8; 16]);
    assert_eq!(packs.named("models/pyramid.gltf").unwrap().0.id(), [7; 16]);

    // Read by its path, as what it is and as nothing else.
    assert_eq!(packs.read("textures/stone.png", EntryKind::Image).unwrap(), Some(vec![4, 5]));
    assert_eq!(packs.read("textures/stone.png", EntryKind::Mesh).unwrap(), None);
    assert_eq!(packs.read("textures/sand.png", EntryKind::Image).unwrap(), None);
}

/// An image entry gives back every setting it was imported with and its KTX2 after them; a
/// variant its switches and its SPIR-V after them; and one cut short is refused.
#[test]
fn an_image_keeps_its_settings_and_a_variant_its_switches() {
    let settings = ImportSettings {
        axes: 1,
        color: 2,
        filter: 3,
        wrap: 4,
        mipmaps: 5,
        mip_filter: 6,
        max_size: 7,
        aniso: 8,
        texture_type: 9,
        compression: 10,
        scale: 11,
        index_format: 12,
        normals: 13,
        smoothing_angle: 14,
        tangents: 15,
        preserve_hierarchy: 16,
        blend_shapes: 0,
        blend_shape_normals: 0,
        cast_shadows: 0,
        receive_shadows: 0,
        import_cameras: 0,
        shape: 0,
        columns: 0,
        rows: 0,
    };
    let image = image_entry(settings, &[0xAB, 0xCD]);
    assert_eq!(image.len(), IMAGE_SETTINGS + 2);
    assert_eq!(image_of("textures/stone.png", &image).unwrap(), (settings, &[0xAB, 0xCD][..]));
    assert!(image_of("textures/stone.png", &image[..IMAGE_SETTINGS - 1]).is_err());

    let variant = variant_entry(Target::WebGl2, "MATERIAL_BIND_GROUP=3u WARM", &[1, 2, 3, 4]);
    assert_eq!(
        variant_of("shaders/glow.wgsl#1", &variant).unwrap(),
        (Target::WebGl2, "MATERIAL_BIND_GROUP=3u WARM", &[1, 2, 3, 4][..])
    );
    assert!(variant_of("shaders/glow.wgsl#1", &variant[..10]).is_err());
    let mut nowhere = variant.clone();
    nowhere[0] = 9;
    assert!(variant_of("shaders/glow.wgsl#1", &nowhere).is_err(), "no GPU the engine has");
}

/// What is not a pack this build reads is refused, saying why: another file, another version, one
/// cut short, and an entry whose bytes are not what it says.
/// An alias names the entry it stands for, as the file a package's importer reads is named for the
/// first thing its import made; one standing for nothing, or for another alias, names nothing.
#[test]
fn an_alias_names_the_entry_it_stands_for() {
    let scratch = Scratch::new("alias");
    let path = scratch.file(MAIN);
    let mut writer = PackWriter::create(&path, [0; 16]).unwrap();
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

    // Fewer names than entries.
    let mut fewer = bytes.clone();
    fewer[36..40].copy_from_slice(&2u32.to_le_bytes());
    assert!(refused(&fewer).contains("a different number of entries"));

    // The first entry's bytes said to start at the file's end.
    let table = u64::from_le_bytes(bytes[16..24].try_into().unwrap()) as usize;
    let mut outside = bytes.clone();
    outside[table + 32..table + 40].copy_from_slice(&(bytes.len() as u64).to_le_bytes());
    assert!(refused(&outside).contains("bytes are not inside it"));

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
    assert_eq!(opened.id(), own.id());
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
