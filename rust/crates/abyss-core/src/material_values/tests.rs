use bevy_asset::Assets;
use bevy_ecs::world::World;
use bevy_material::AlphaMode;
use bevy_pbr::StandardMaterial;

use super::{MaterialValue, StandardValue, linear_to_srgb, number, srgb_to_linear, word};
use crate::layout::FieldKind;
use crate::surface::SurfaceMaterial;

/// Each of the surface's values reads back what was written, by the name game code gives it, and
/// tiling and offset each keep the other.
#[test]
fn each_value_of_the_surface_is_read_back_as_written() {
    let mut material = StandardMaterial::default();
    StandardValue::Color.write(&mut material, &[0.2, 0.4, 0.6, 0.8]);
    StandardValue::Emissive.write(&mut material, &[1.0, 2.0, 3.0, 1.0]);
    StandardValue::Metallic.write(&mut material, &[0.25]);
    StandardValue::Roughness.write(&mut material, &[0.75]);
    StandardValue::Reflectance.write(&mut material, &[0.1]);
    StandardValue::Tiling.write(&mut material, &[2.0, 3.0]);
    StandardValue::Offset.write(&mut material, &[0.5, 0.25]);

    let close = |a: [f32; 4], b: [f32; 4]| a.iter().zip(b).all(|(x, y)| (x - y).abs() < 1e-5);
    assert!(close(StandardValue::Color.read(&material), [0.2, 0.4, 0.6, 0.8]));
    assert!(close(StandardValue::Emissive.read(&material), [1.0, 2.0, 3.0, 1.0]));
    assert!(close(StandardValue::Metallic.read(&material), [0.25, 0.0, 0.0, 0.0]));
    assert!(close(StandardValue::Roughness.read(&material), [0.75, 0.0, 0.0, 0.0]));
    assert!(close(StandardValue::Reflectance.read(&material), [0.1, 0.0, 0.0, 0.0]));
    assert!(
        close(StandardValue::Tiling.read(&material), [2.0, 3.0, 0.0, 0.0]),
        "kept by the offset after"
    );
    assert!(close(StandardValue::Offset.read(&material), [0.5, 0.25, 0.0, 0.0]));

    for value in StandardValue::ALL {
        assert_eq!(StandardValue::named(value.name()), Some(value));
    }
    assert_eq!(StandardValue::named("base_color"), None);
}

/// A cutoff is a cut-out material's alone: written to one, it cuts there; to any other, nothing
/// changes, and it reads as Bevy's own default.
#[test]
fn a_cutoff_is_a_cut_out_materials_alone() {
    let mut cut = StandardMaterial { alpha_mode: AlphaMode::Mask(0.5), ..Default::default() };
    StandardValue::AlphaCutoff.write(&mut cut, &[0.3]);
    assert_eq!(cut.alpha_mode, AlphaMode::Mask(0.3));

    let mut blended = StandardMaterial { alpha_mode: AlphaMode::Blend, ..Default::default() };
    StandardValue::AlphaCutoff.write(&mut blended, &[0.3]);
    assert_eq!(blended.alpha_mode, AlphaMode::Blend);
    assert_eq!(StandardValue::AlphaCutoff.read(&blended)[0], 0.5);
}

/// A shader's integer moves through the numbers between and is written as the nearest one, its
/// sign kept; a float is its bits.
#[test]
fn a_shaders_integer_is_written_as_the_nearest_one() {
    assert_eq!(word(FieldKind::I32, -2.6), (-3i32).cast_unsigned());
    assert_eq!(number(FieldKind::I32, (-3i32).cast_unsigned()), -3.0);
    assert_eq!(word(FieldKind::U32, 2.4), 2);
    assert_eq!(word(FieldKind::U32, -1.0), 0, "no unsigned number below none");
    assert_eq!(word(FieldKind::F32, 1.5), 1.5f32.to_bits());
    assert_eq!(number(FieldKind::F32, 1.5f32.to_bits()), 1.5);
}

/// A value of a surface found by name is read and written through the world's materials, and
/// once its material is gone it reads as nothing and takes nothing.
#[test]
fn a_value_is_read_and_written_until_its_material_goes() {
    let mut world = World::new();
    world.init_resource::<Assets<SurfaceMaterial>>();
    let handle = world.resource_mut::<Assets<SurfaceMaterial>>().add(SurfaceMaterial::default());
    let metallic =
        MaterialValue::Standard { material: handle.id(), value: StandardValue::Metallic };

    assert!(metallic.write(&mut world, &[0.6]));
    assert_eq!(metallic.read(&world), Some(vec![0.6]));
    assert_eq!(metallic.count(), 1);
    assert!(!metallic.whole());

    world.resource_mut::<Assets<SurfaceMaterial>>().remove(handle.id());
    assert_eq!(metallic.read(&world), None);
    assert!(!metallic.write(&mut world, &[0.1]));
}

/// A color part's trip to linear and back is Bevy's to within a float's last places, but exact at
/// 0 and 1, so a file's white stays white; below 0 is left alone and past 1 keeps growing.
#[test]
fn a_color_goes_linear_and_back_as_csharps_does() {
    for value in [0.04, 0.2, 0.5, 0.8, 2.0] {
        let linear = srgb_to_linear(value);
        let bevys = bevy_color::Srgba::gamma_function(value);
        assert!((linear - bevys).abs() <= 1e-6 * bevys.max(1.0), "{value}");
        assert!((linear_to_srgb(linear) - value).abs() < 1e-6, "{value}");
    }

    assert_eq!((srgb_to_linear(1.0), linear_to_srgb(1.0)), (1.0, 1.0));
    assert_eq!((srgb_to_linear(0.0), linear_to_srgb(0.0)), (0.0, 0.0));
    assert_eq!(linear_to_srgb(srgb_to_linear(1.0)), 1.0);
    assert_eq!((srgb_to_linear(-0.5), linear_to_srgb(-0.5)), (-0.5, -0.5));
    assert!(srgb_to_linear(2.0) > 4.0);
}
