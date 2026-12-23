//! What a load gives back by itself, so a scene need not save it.
//!
//! # The rule this serves
//!
//! A scene saves what someone chose and leaves out what a load would give back unchanged. Two
//! things come back by themselves:
//!
//! - What another component requires. In Bevy a component's required components come with it: a
//!   mesh brings a `Visibility`, a camera brings a `Camera`, a projection and more. A load adds
//!   each component the standard way, so its requirements come along, including one added in a
//!   later version.
//! - What a field starts as. A load gives every component it adds a starting value before writing
//!   what the file says (the type's default, as Add Component gives it, or the value a
//!   requirement gives), so a field the file does not mention holds that.
//!
//! So both are one question: what would a load give this entity, field by field? A field holding
//! exactly that need not be saved, and a required component whose every field does need not be
//! saved at all.
//!
//! # Why a probe entity
//!
//! What a requirement gives is not always the type's default: a requirement can name its own
//! constructor (`#[require(Projection = ...)]`), and Bevy keeps it where nothing outside
//! `bevy_ecs` can call it (bevy_ecs 0.20.1, `src/component/required.rs:26-29`, and `:103`).
//! Comparing with the default would then leave out a value the load would not give back. And it
//! has to be this world: a requirement can be registered at run time rather than on the type, as
//! the one giving a mesh its `Visibility` is (bevy_camera 0.20.1, `src/visibility/mod.rs:500`). So
//! the engine asks Bevy: an empty entity is given the components a load would add, the way the
//! load adds them; what it then holds is compared with the real entity, both as a scene would
//! save them; and the probe is despawned.
//!
//! Its hooks run, as they would for a load. One that panics (a game's that expects something the
//! empty entity lacks, say) is logged, and every component is saved in full: a scene slightly
//! longer than needed is the safe side to err on.
//!
//! # Every field, when a component or a project asks
//!
//! A saved value keeps its meaning when a default changes in a later version; an omitted one
//! takes the new default. A component that must keep its values whatever its author or Bevy later
//! decides says so, and a scene then saves every field of it:
//!
//! ```
//! use abyss_core::implied::ReflectSerializeAllFields;
//! # use bevy_ecs::{component::Component, reflect::ReflectComponent};
//! # use bevy_reflect::{Reflect, std_traits::ReflectDefault};
//!
//! #[derive(Component, Reflect, Default)]
//! #[reflect(Component, Default, SerializeAllFields)]
//! struct Balance {
//!     damage: f32,
//! }
//! ```
//!
//! A C#-declared component says it with `[SerializeAllFields]`, and a project that wants it for
//! every component says so once. The scene does the rest; see `Abyss.Core.Scenes.SceneFile`.

use std::panic::{AssertUnwindSafe, catch_unwind};

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_ecs::world::World;
use bevy_reflect::CreateTypeData;

use crate::caught::Caught;
use crate::error::{AbyssError, AbyssResult};
use crate::layout::FieldDescriptor;

/// Marks a component every field of which a scene writes, a load giving it back or not.
///
/// Registered by `#[reflect(SerializeAllFields)]`; see the module docs.
#[derive(Clone, Copy, Debug, Default)]
pub struct ReflectSerializeAllFields;

impl<T> CreateTypeData<T> for ReflectSerializeAllFields {
    fn create_type_data(_: ()) -> Self {
        ReflectSerializeAllFields
    }
}

/// Whether a scene writes every field of the component; see [`ReflectSerializeAllFields`].
///
/// `false` for anything with no Rust type: a component declared from C# says it on the C# side.
pub fn serializes_all_fields(world: &World, component: ComponentId) -> bool {
    let Some(type_id) = world.components().get_info(component).and_then(|info| info.type_id())
    else {
        return false;
    };

    world.get_resource::<AppTypeRegistry>().is_some_and(|registry| {
        registry.read().get_type_data::<ReflectSerializeAllFields>(type_id).is_some()
    })
}

/// How a load starts one of the components it adds.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Start {
    /// Added as Add Component adds it: the type's own default, made through Bevy's registry, with
    /// what it requires alongside. What has no default a load could add is left off.
    Default,
    /// Made from these bytes, as a load spawns a component declared plain; see
    /// [`crate::AbyssWorld::start_value`].
    Bytes(Vec<u8>),
}

/// What a load would give one component by itself, field by field.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Given {
    /// Whether a load brings the component at all.
    pub brought: bool,
    /// One answer for each field of the table asked with, in its order: whether the entity holds
    /// what the load gives it.
    pub fields: Vec<bool>,
    /// One answer for each enum the component holds, in the order [`crate::choice::choices_of`]
    /// gives them: the same question, less what Bevy works out inside the enum's variant, which a
    /// load has Bevy work out again ([`crate::computed::computed_fields`]).
    pub choices: Vec<bool>,
    /// Of the enums that differ, by path, what a scene writes of each: its variant with only the
    /// fields the load does not give as they are ([`crate::choice::difference`]). One not here is
    /// written whole.
    pub differences: Vec<(String, String)>,
}

impl Given {
    /// Nothing given: what is answered when the probe could not be asked.
    fn nothing(fields: usize, choices: usize) -> Self {
        Self {
            brought: false,
            fields: vec![false; fields],
            choices: vec![false; choices],
            differences: Vec::new(),
        }
    }
}

/// What a load would give each of `asked` by itself, were the entity built from nothing with
/// `roots`, one after another, the way a load adds them.
///
/// Each of `asked` comes with the field table its answers follow; see
/// [`crate::AbyssWorld::component_fields`]. A component the load does not bring is answered
/// `brought: false` and nothing given; so is every one when a hook panics. In a game's executable,
/// built to abort on a panic, such a hook ends the game instead, as it would when the scene being
/// written is loaded.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is not there.
pub fn given(
    world: &mut World,
    entity: Entity,
    roots: &[(ComponentId, Start)],
    asked: &[(ComponentId, &[FieldDescriptor])],
) -> AbyssResult<Vec<Given>> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }

    if asked.is_empty() {
        return Ok(Vec::new());
    }

    crate::caught::install();
    let probe = world.spawn_empty().id();

    let answered = catch_unwind(AssertUnwindSafe(|| {
        for (root, start) in roots {
            match start {
                Start::Default => match crate::reflect::insert_default(world, probe, *root) {
                    Ok(_) | Err(AbyssError::ComponentHasNoDefault(_)) => {}
                    Err(other) => return Err(other),
                },
                Start::Bytes(bytes) => insert_bytes(world, probe, *root, bytes)?,
            }
        }

        world.flush();
        Ok(asked
            .iter()
            .map(|&(component, fields)| compare(world, entity, probe, component, fields))
            .collect())
    }));

    // Taken away whatever happened, so nothing of the question is left in the world.
    let _ = catch_unwind(AssertUnwindSafe(|| {
        world.despawn(probe);
        world.flush();
    }));

    match answered {
        Ok(answer) => answer,
        Err(payload) => {
            bevy_log::warn!(
                "a component's hook panicked while the engine worked out what a load would bring \
                 back, {}; the scene writes every component out in full",
                Caught::of(&*payload)
            );
            Ok(asked
                .iter()
                .map(|&(component, fields)| {
                    Given::nothing(fields.len(), crate::choice::choices_of(world, component).len())
                })
                .collect())
        }
    }
}

/// Puts a component made from bytes on the probe, holding `bytes`, as a load spawns it.
fn insert_bytes(
    world: &mut World,
    probe: Entity,
    component: ComponentId,
    bytes: &[u8],
) -> AbyssResult<()> {
    let layout = world
        .components()
        .get_info(component)
        .ok_or(AbyssError::ComponentNotRegistered(component.index() as u32))?
        .layout();

    let mut target =
        world.get_entity_mut(probe).map_err(|_| AbyssError::EntityNotFound(probe.to_bits()))?;

    if target.contains_id(component) {
        return Ok(());
    }

    let value = crate::world::OwnedValue::holding(layout, bytes);

    // SAFETY: `insert_by_id` requires the pointer to reference a valid, owned value of the
    // component. The caller passes bytes only for a component made from bytes - declared from C#
    // as plain data, or one of the engine's own plain components - for which every byte pattern is
    // a value, and `holding` allocated it with the component's own layout.
    unsafe {
        target.insert_by_id(component, value.owning_ptr());
    }

    Ok(())
}

/// What the probe gives one component, against what the entity holds, **as a scene writes it**:
/// the numbers at the offsets its field table names, one field at a time, and the value of every
/// enum it holds.
///
/// Not the whole value, compared by reflection. A camera holds matrices Bevy fills in once it has
/// drawn, and some of Bevy's types reflection cannot compare at all - `CameraMainTextureUsages` is
/// opaque to it (bevy_camera 0.20.1, `src/camera.rs:1046-1049`). What the file would hold is the
/// question, and the parts it cannot hold come back as a load gives them either way. Which of these
/// a scene leaves to Bevy - a camera's matrices - is for the caller, which knows what it writes;
/// but not inside an enum, which the caller sees only whole, so its variant's aspect ratio and the
/// like are left out here ([`crate::choice::difference`]).
fn compare(
    world: &World,
    entity: Entity,
    probe: Entity,
    component: ComponentId,
    fields: &[FieldDescriptor],
) -> Given {
    let choices = crate::choice::choices_of(world, component);

    let (Ok(held), Ok(brought)) = (world.get_entity(entity), world.get_entity(probe)) else {
        return Given::nothing(fields.len(), choices.len());
    };
    let (Ok(held), Ok(brought)) = (held.get_by_id(component), brought.get_by_id(component)) else {
        return Given::nothing(fields.len(), choices.len());
    };

    let size = world.components().get_info(component).map_or(0, |info| info.layout().size());

    let fields = fields
        .iter()
        .map(|field| {
            let (start, length) = (field.offset as usize, field.size() as usize);

            if start + length > size {
                return false;
            }

            // SAFETY: both pointers are to a value of this component, `size` bytes long, and the
            // range was checked to lie inside it. A described field is a number, so its bytes are
            // initialized in both.
            unsafe {
                core::slice::from_raw_parts(held.as_ptr().add(start), length)
                    == core::slice::from_raw_parts(brought.as_ptr().add(start), length)
            }
        })
        .collect();

    let mut differences = Vec::new();

    let same = if choices.is_empty() {
        Vec::new()
    } else {
        match (
            crate::choice::read(world, entity, component),
            crate::choice::read(world, probe, component),
        ) {
            (Ok(held), Ok(brought)) => {
                let value = |values: &[(String, String)], path: &str| {
                    values.iter().find(|(at, _)| at == path).map(|(_, value)| value.clone())
                };

                // One neither can write down is the same either way: the file holds nothing of it.
                // Nor is one that differs only in what Bevy works out inside it, which a load has
                // Bevy work out again - a camera's aspect ratio.
                choices
                    .iter()
                    .map(|choice| {
                        // A sprite's image, which reflection does not read: the same image or not.
                        // A UI element's image and its material, and a document's stylesheets,
                        // the same: the same files or not.
                        if crate::choice::kept_by_the_world(choice) {
                            if let Some(same) = same_in_ui(world, choice, component, entity, probe)
                            {
                                return same;
                            }
                            return if crate::sprite::material::is_sprite_shading(world, component) {
                                crate::sprite::material::same_material(world, entity, probe)
                            } else if crate::particles::texture::is_emitter(world, component) {
                                if choice.path == crate::particles::material::MATERIAL_CHOICE {
                                    crate::particles::material::same_material(world, entity, probe)
                                } else if choice.path == crate::particles::mesh::MESH_CHOICE {
                                    crate::particles::mesh::same_mesh(world, entity, probe)
                                } else if choice.path
                                    == crate::particles::trails::TRAIL_TEXTURE_CHOICE
                                {
                                    crate::particles::trails::same_trail_texture(
                                        world, entity, probe,
                                    )
                                } else if choice.path
                                    == crate::particles::trails::TRAIL_MATERIAL_CHOICE
                                {
                                    crate::particles::trails::same_trail_material(
                                        world, entity, probe,
                                    )
                                } else {
                                    crate::particles::texture::same_texture(world, entity, probe)
                                }
                            } else if crate::trail::is_trail(world, component) {
                                if choice.path == crate::trail::MATERIAL_CHOICE {
                                    crate::trail::same_material(world, entity, probe)
                                } else {
                                    crate::trail::same_texture(world, entity, probe)
                                }
                            } else if crate::line::is_line(world, component) {
                                if choice.path == crate::line::MATERIAL_CHOICE {
                                    crate::line::same_material(world, entity, probe)
                                } else {
                                    crate::line::same_texture(world, entity, probe)
                                }
                            } else if crate::tilemap::is_tilemap(world, component) {
                                crate::tilemap::same_tileset(world, entity, probe)
                            } else if crate::skybox::is_skybox(world, component) {
                                crate::skybox::same_image(world, entity, probe)
                            } else if crate::volumetric::is_fog_volume(world, component) {
                                crate::volumetric::same_density(world, entity, probe)
                            } else if crate::clouds::is_clouds(world, component) {
                                crate::clouds::same_texture(world, entity, probe, &choice.path)
                            } else if crate::particles::field::is_force_field(world, component) {
                                crate::particles::field::same_vector_field(world, entity, probe)
                            } else if crate::terrain::is_terrain(world, component) {
                                crate::terrain::same_layers(world, entity, probe)
                            } else {
                                crate::sprite::same_image(world, entity, probe)
                            };
                        }

                        if value(&held, &choice.path) == value(&brought, &choice.path) {
                            return true;
                        }

                        match crate::choice::difference(world, entity, probe, component, choice) {
                            crate::choice::Written::Nothing => true,
                            crate::choice::Written::Part(part) => {
                                differences.push((choice.path.clone(), part));
                                false
                            }
                            crate::choice::Written::Whole => false,
                        }
                    })
                    .collect()
            }
            _ => vec![false; choices.len()],
        }
    };

    Given { brought: true, fields, choices: same, differences }
}

/// Whether `entity` and `probe` hold the same of a choice the interface keeps - a document's
/// stylesheets, a UI element's material or image - or none for a choice of another's.
#[cfg(feature = "ui")]
fn same_in_ui(
    world: &World,
    choice: &crate::choice::Choice,
    component: ComponentId,
    entity: Entity,
    probe: Entity,
) -> Option<bool> {
    if choice.path == crate::ui::style::SHEETS_CHOICE {
        Some(crate::ui::style::same_sheets(world, entity, probe))
    } else if crate::ui::material::is_material_node(world, component) {
        Some(crate::ui::material::same_material(world, entity, probe))
    } else if crate::ui::image::is_image_node(world, component) {
        Some(crate::ui::image::same_image(world, entity, probe))
    } else {
        None
    }
}

/// None: a game built without the interface keeps none of its choices.
#[cfg(not(feature = "ui"))]
fn same_in_ui(
    _: &World,
    _: &crate::choice::Choice,
    _: ComponentId,
    _: Entity,
    _: Entity,
) -> Option<bool> {
    None
}

#[cfg(test)]
mod tests {
    use bevy_ecs::component::Component;
    use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent};
    use bevy_reflect::Reflect;
    use bevy_reflect::std_traits::ReflectDefault;

    use super::*;

    /// Required by [`Lamp`] with a value of its own rather than its default.
    #[derive(Component, Reflect, Default, Debug, Clone, Copy, PartialEq)]
    #[reflect(Component, Default, PartialEq)]
    struct Glow(f32);

    /// Required by [`Lamp`] with its default.
    #[derive(Component, Reflect, Default, Debug, Clone, Copy, PartialEq)]
    #[reflect(Component, Default, PartialEq)]
    struct Switched(bool);

    /// Requires both.
    #[derive(Component, Reflect, Default, Debug, Clone, Copy, PartialEq)]
    #[reflect(Component, Default, PartialEq)]
    #[require(Glow = Glow(3.0), Switched)]
    struct Lamp;

    /// Two numbers, one of which starts other than at zero.
    #[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
    #[reflect(Component, Default, PartialEq, SerializeAllFields)]
    struct Pace {
        speed: f32,
        limit: f32,
    }

    impl Default for Pace {
        fn default() -> Self {
            Self { speed: 0.0, limit: 10.0 }
        }
    }

    /// Panics as it is added to anything.
    #[derive(Component, Reflect, Default, Debug, Clone, Copy, PartialEq)]
    #[reflect(Component, Default, PartialEq)]
    #[component(on_add = refuse)]
    struct Fragile;

    fn refuse(_: bevy_ecs::world::DeferredWorld, _: bevy_ecs::lifecycle::HookContext) {
        panic!("a fragile component was added");
    }

    fn world() -> World {
        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        {
            let mut registry = registry.write();
            registry.register::<Glow>();
            registry.register::<Switched>();
            registry.register::<Lamp>();
            registry.register::<Pace>();
            registry.register::<Fragile>();
        }
        world.insert_resource(registry);
        world
    }

    fn ids(world: &mut World) -> (ComponentId, ComponentId, ComponentId) {
        (
            world.register_component::<Lamp>(),
            world.register_component::<Glow>(),
            world.register_component::<Switched>(),
        )
    }

    /// The table a scene would write of a registered component.
    fn table(world: &World, component: ComponentId) -> &'static [FieldDescriptor] {
        crate::reflect::registered_fields(world, component).unwrap_or_default()
    }

    /// Whether every field and enum of each answer is given, and the component brought.
    fn whole(answers: &[Given]) -> Vec<bool> {
        answers
            .iter()
            .map(|given| {
                given.brought
                    && given.fields.iter().all(|&same| same)
                    && given.choices.iter().all(|&same| same)
            })
            .collect()
    }

    fn ask(
        world: &mut World,
        entity: Entity,
        roots: &[ComponentId],
        asked: &[ComponentId],
    ) -> Vec<Given> {
        let roots = roots.iter().map(|&root| (root, Start::Default)).collect::<Vec<_>>();
        let tables =
            asked.iter().map(|&component| (component, table(world, component))).collect::<Vec<_>>();
        given(world, entity, &roots, &tables).unwrap()
    }

    #[test]
    fn what_a_requirement_gives_is_given_and_what_was_changed_is_not() {
        let mut world = world();
        let (lamp, glow, switched) = ids(&mut world);

        let untouched = world.spawn(Lamp).id();
        let changed = world.spawn((Lamp, Glow(5.0), Switched(true))).id();

        assert_eq!(whole(&ask(&mut world, untouched, &[lamp], &[glow, switched])), [true, true]);
        assert_eq!(whole(&ask(&mut world, changed, &[lamp], &[glow, switched])), [false, false]);
    }

    /// The case comparing with the type's default would get wrong: `Glow(0.0)` is the default, and
    /// a load would give `Glow(3.0)`.
    #[test]
    fn a_requirement_s_own_value_is_what_is_compared_not_the_default() {
        let mut world = world();
        let (lamp, glow, _) = ids(&mut world);

        let dimmed = world.spawn((Lamp, Glow(0.0))).id();

        assert_eq!(whole(&ask(&mut world, dimmed, &[lamp], &[glow])), [false]);
    }

    #[test]
    fn nothing_brings_what_no_root_brings() {
        let mut world = world();
        let (_, glow, _) = ids(&mut world);

        let alone = world.spawn(Glow(3.0)).id();
        let answer = ask(&mut world, alone, &[], &[glow]);

        assert!(!answer[0].brought);
        assert_eq!(answer[0].fields, [false]);
    }

    /// A root is compared with the default it is added with, one field at a time: the field
    /// somebody changed is not given, and the one still at its default is - `limit`'s being ten.
    #[test]
    fn a_field_at_what_a_load_starts_it_as_is_given_and_one_changed_is_not() {
        let mut world = world();
        let pace = world.register_component::<Pace>();

        let quick = world.spawn(Pace { speed: 4.0, limit: 10.0 }).id();
        let answer = ask(&mut world, quick, &[pace], &[pace]);

        let names = table(&world, pace)
            .iter()
            .map(|field| field.name.to_str().unwrap())
            .collect::<Vec<_>>();
        assert_eq!(names, ["speed", "limit"]);
        assert!(answer[0].brought);
        assert_eq!(answer[0].fields, [false, true]);

        let capped = world.spawn(Pace { speed: 0.0, limit: 0.0 }).id();
        assert_eq!(
            ask(&mut world, capped, &[pace], &[pace])[0].fields,
            [true, false],
            "zero is not what it starts as"
        );
    }

    /// What a load makes from bytes starts as the bytes it is given, not as a default.
    #[test]
    fn a_component_made_from_bytes_is_compared_with_what_it_is_made_from() {
        let mut world = world();
        let pace = world.register_component::<Pace>();
        let quick = world.spawn(Pace { speed: 4.0, limit: 10.0 }).id();
        let fields = table(&world, pace);

        let mut bytes = vec![0u8; 8];
        bytes[..4].copy_from_slice(&4.0f32.to_ne_bytes());

        let answer =
            given(&mut world, quick, &[(pace, Start::Bytes(bytes))], &[(pace, fields)]).unwrap();

        assert_eq!(answer[0].fields, [true, false]);
    }

    #[test]
    fn a_component_says_every_field_of_it_is_written_through_its_registration() {
        let mut world = world();
        let pace = world.register_component::<Pace>();
        let (lamp, _, _) = ids(&mut world);

        assert!(serializes_all_fields(&world, pace));
        assert!(!serializes_all_fields(&world, lamp));
    }

    /// A button added before its Node, as the probe adds what a scene's element holds, is answered
    /// as any element is: what flair keeps of it comes with the type flair gives it.
    #[test]
    fn a_button_added_before_its_node_is_answered() {
        let mut engine = crate::AbyssWorld::with(&crate::world::WorldSetup::assets(None)).unwrap();
        let world = engine.bevy_world_mut();
        let node = world.register_component::<bevy_ui::Node>();
        let button = world.register_component::<bevy_ui_widgets::Button>();
        let pressed = world.spawn((bevy_ui::Node::default(), bevy_ui_widgets::Button)).id();

        let answer = ask(world, pressed, &[button, node], &[node]);

        assert!(!answer[0].fields.is_empty());
        assert!(answer[0].fields.iter().all(|same| *same), "{:?}", answer[0].fields);
        let alone = world.spawn(bevy_ui_widgets::Button).id();
        assert!(world.get::<bevy_flair::style::components::StyleData>(alone).is_some());
    }

    #[test]
    fn the_probe_is_taken_away() {
        let mut world = world();
        let (lamp, glow, _) = ids(&mut world);
        let lit = world.spawn(Lamp).id();
        let before = world.entities().count_spawned();

        ask(&mut world, lit, &[lamp], &[glow]);

        assert_eq!(world.entities().count_spawned(), before);
    }

    #[test]
    fn a_hook_that_panics_is_said_and_everything_is_written() {
        crate::log::install();
        let from = crate::log::latest();

        let mut world = world();
        let (lamp, glow, _) = ids(&mut world);
        let fragile = world.register_component::<Fragile>();
        let lit = world.spawn(Lamp).id();
        let before = world.entities().count_spawned();

        let answer = ask(&mut world, lit, &[lamp, fragile], &[glow]);
        assert_eq!(
            answer,
            [Given {
                brought: false,
                fields: vec![false],
                choices: Vec::new(),
                differences: Vec::new()
            }]
        );
        assert_eq!(world.entities().count_spawned(), before, "and the probe is gone");

        let mut said = Vec::new();
        let mut after = from;
        while let Some((sequence, message)) =
            crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
        {
            after = sequence;
            if message.contains("a fragile component was added") {
                said.push(message);
            }
        }

        assert_eq!(said.len(), 1, "{said:?}");
        assert!(said[0].contains("the scene writes every component out in full"), "{said:?}");
    }

    #[test]
    fn an_entity_that_is_not_there_is_an_error() {
        let mut world = world();
        let (lamp, glow, _) = ids(&mut world);
        let gone = world.spawn_empty().id();
        world.despawn(gone);

        assert!(matches!(
            given(&mut world, gone, &[(lamp, Start::Default)], &[(glow, &[])]),
            Err(AbyssError::EntityNotFound(_))
        ));
    }

    /// A camera with the ids of what `Camera3d` brings, in an engine world, where Bevy's types
    /// are registered as they are in the editor's.
    fn camera() -> (crate::AbyssWorld, Entity, [ComponentId; 2]) {
        let mut engine = crate::AbyssWorld::new();
        let world = engine.bevy_world_mut();
        let ids = [
            world.register_component::<bevy_camera::Camera3d>(),
            world.register_component::<bevy_camera::Camera>(),
        ];
        let entity = world.spawn_empty().id();
        crate::reflect::insert_default(world, entity, ids[0]).unwrap();
        (engine, entity, ids)
    }

    /// What Bevy works out inside a camera once it has drawn is answered as it is - changed - and
    /// what somebody sets beside it is answered on its own: the caller leaves the first to Bevy.
    #[test]
    fn a_camera_bevy_has_drawn_with_differs_only_in_what_bevy_worked_out() {
        let (mut engine, entity, [camera3d, camera]) = camera();
        let world = engine.bevy_world_mut();
        let fields = table(world, camera);
        let computed = crate::computed::computed_fields(world, camera);
        let written = |answer: &Given| {
            fields
                .iter()
                .zip(&answer.fields)
                .filter(|(field, _)| {
                    !computed
                        .iter()
                        .any(|path| crate::computed::covers(path, field.name.to_str().unwrap()))
                })
                .all(|(_, &same)| same)
        };

        world.get_mut::<bevy_camera::Camera>(entity).unwrap().computed.clip_from_view =
            bevy_math::Mat4::from_scale(bevy_math::Vec3::splat(2.0));
        let drawn = ask(world, entity, &[camera3d], &[camera]).remove(0);
        assert!(drawn.brought);
        assert!(written(&drawn), "what Bevy worked out is all that differs");
        assert!(drawn.fields.iter().any(|&same| !same), "and it does differ");

        world.get_mut::<bevy_camera::Camera>(entity).unwrap().order = 2;
        let ordered = ask(world, entity, &[camera3d], &[camera]).remove(0);
        assert!(!written(&ordered));
    }

    /// A camera whose aspect ratio alone changed is answered as the load gives it, since Bevy works
    /// the ratio out again (see `computed_fields`); one whose field of view changed too has its
    /// projection written as that alone; and one whose projection is orthographic has it written as
    /// what differs from Bevy's 3D orthographic projection, which choosing it starts it as, since
    /// that is what its `FromWorld` gives (bevy_camera 0.20.1, `src/projection.rs:760-764`).
    #[test]
    fn a_camera_whose_aspect_ratio_alone_changed_is_as_the_load_gives_it() {
        fn shape(
            world: &mut World,
            entity: Entity,
            change: impl FnOnce(&mut bevy_camera::PerspectiveProjection),
        ) {
            let mut projection = world.get_mut::<bevy_camera::Projection>(entity).unwrap();
            let bevy_camera::Projection::Perspective(perspective) = &mut *projection else {
                panic!("a camera starts as a perspective one");
            };
            change(perspective);
        }

        let (mut engine, entity, [camera3d, _]) = camera();
        let world = engine.bevy_world_mut();
        let projection = world.register_component::<bevy_camera::Projection>();

        shape(world, entity, |perspective| perspective.aspect_ratio = 2.0);
        let answer = ask(world, entity, &[camera3d], &[projection]).remove(0);
        assert_eq!((answer.choices, answer.differences), (vec![true], Vec::new()));

        shape(world, entity, |perspective| perspective.fov = 0.5);
        let answer = ask(world, entity, &[camera3d], &[projection]).remove(0);
        assert_eq!(answer.choices, [false]);
        assert_eq!(
            answer.differences,
            [(String::new(), r#"{"Perspective":{"fov":0.5}}"#.to_string())]
        );

        *world.get_mut::<bevy_camera::Projection>(entity).unwrap() =
            bevy_camera::Projection::Orthographic(bevy_camera::OrthographicProjection::default_3d());
        let answer = ask(world, entity, &[camera3d], &[projection]).remove(0);
        assert_eq!(answer.choices, [false]);
        assert_eq!(answer.differences, [(String::new(), r#"{"Orthographic":{}}"#.to_string())]);

        *world.get_mut::<bevy_camera::Projection>(entity).unwrap() =
            bevy_camera::Projection::Orthographic(bevy_camera::OrthographicProjection {
                scale: 0.5,
                ..bevy_camera::OrthographicProjection::default_3d()
            });
        let answer = ask(world, entity, &[camera3d], &[projection]).remove(0);
        assert_eq!(
            answer.differences,
            [(String::new(), r#"{"Orthographic":{"scale":0.5}}"#.to_string())]
        );

        *world.get_mut::<bevy_camera::Projection>(entity).unwrap() =
            bevy_camera::Projection::default();
        let answer = ask(world, entity, &[camera3d], &[projection]).remove(0);
        assert_eq!((answer.choices, answer.differences), (vec![true], Vec::new()));
    }

    /// A component reflection cannot see into holds nothing a scene could write, so whatever it
    /// holds, the load gives it the same: `CameraMainTextureUsages`, which every camera brings,
    /// though it holds other flags than its default's.
    #[test]
    fn what_a_scene_cannot_write_of_a_component_is_not_compared() {
        let mut engine = crate::AbyssWorld::new();
        let world = engine.bevy_world_mut();

        let camera3d = world.register_component::<bevy_camera::Camera3d>();
        let usages = world.register_component::<bevy_camera::CameraMainTextureUsages>();
        let entity = world.spawn_empty().id();
        crate::reflect::insert_default(world, entity, camera3d).unwrap();
        world.get_mut::<bevy_camera::CameraMainTextureUsages>(entity).unwrap().0 =
            bevy_render::render_resource::TextureUsages::empty();

        assert_eq!(whole(&ask(world, entity, &[camera3d], &[usages])), [true]);
    }

    /// `Exposure`, which reflection cannot see into either, is compared by the number its table
    /// names: one a person set is not what the load gives.
    #[test]
    fn a_cameras_exposure_is_compared_by_its_number() {
        let mut engine = crate::AbyssWorld::new();
        let world = engine.bevy_world_mut();
        world.register_required_components::<bevy_camera::Camera3d, bevy_camera::Exposure>();

        let camera3d = world.register_component::<bevy_camera::Camera3d>();
        let exposure = world.register_component::<bevy_camera::Exposure>();
        let entity = world.spawn_empty().id();
        crate::reflect::insert_default(world, entity, camera3d).unwrap();
        assert_eq!(whole(&ask(world, entity, &[camera3d], &[exposure])), [true]);

        world.get_mut::<bevy_camera::Exposure>(entity).unwrap().ev100 = 12.0;
        assert_eq!(whole(&ask(world, entity, &[camera3d], &[exposure])), [false]);
        assert_eq!(
            crate::reflect::registered_is_complete(world, exposure),
            Some(true),
            "all of it"
        );
    }
}
