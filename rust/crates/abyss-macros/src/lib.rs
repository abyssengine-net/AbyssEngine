//! # abyss-macros
//!
//! `#[editor_only]`, which `abyss-ffi` puts on each entry point only the editor calls: one that
//! imports a model, a texture or a sound, previews an asset, moves a file to the trash, makes a
//! game's executable icon, or draws and moves the Scene panel's tools.
//!
//! # One function, two builds
//!
//! The engine is built with its `editor` feature for the library the editor and `dotnet run`
//! load, and without it for a game's executable (see `abyss-player`). With it, a marked function
//! is as written. Without it, it is the same entry point, with the same arguments, which ignores
//! them and fails, saying it is editor-only: what it would have done is not in the executable,
//! nor the crates it would have used.
//!
//! `#[nothing_in_a_built_game]` marks an entry point the editor alone shows anything of, which a
//! game's code may still call: a drawing over the Scene panel, from a package's editing tools.
//! Without the editor, it does nothing and succeeds, as a gizmo drawn there does, since a game's
//! executable has no Scene panel for it to be on.
//!
//! The entry point stays because the game's C# still names it. The engine's C# is one assembly
//! for the editor and for a game, and a built game calls the engine's functions directly (.NET's
//! `DirectPInvoke`), so each function it names must exist to link against, whether or not the
//! game ever calls it.
//!
//! A refusing function's pointers point to `c_void` instead of the written types: those types
//! are the editor's and not in the build either, and a function that reads nothing it is given
//! is called the same whatever its pointers point to.
//!
//! # A module a game uses nothing of
//!
//! `#[module("audio")]` does the same for an entry point of one of the engine's modules - audio,
//! UI, 3D and the rest - each a cargo feature of `abyss-core` and `abyss-ffi` of the same name.
//! A game's executable is built with only the modules it uses, which keeps out the crates and the
//! systems of the rest; an entry point of one it was built without is there to link against, and
//! fails, naming the module.
//!
//! # A leaf
//!
//! `#[leaf]` marks an entry point C# calls without .NET's GC transition, its import marked
//! `[SuppressGCTransition]`: short, never waiting and never calling into .NET, as
//! `abyss_core::leaf` says. Its body runs with `abyss_core::leaf::Running` alive, which in a build
//! with debug assertions makes each call into .NET fail under it, and is nothing otherwise.

use proc_macro::TokenStream;
use quote::{ToTokens, quote};
use syn::spanned::Spanned;
use syn::{FnArg, ItemFn, Pat, PatWild, ReturnType, Type, parse_macro_input, parse_quote};

/// Marks an `abyss_*` entry point as the editor's; see the crate's notes. The function returns the
/// `i32` status every entry point does, which is how its refusal is said: the code of
/// `AbyssError::NotInBuiltGame`, from `abyss_ffi::refused_in_a_built_game`.
#[proc_macro_attribute]
pub fn editor_only(attribute: TokenStream, item: TokenStream) -> TokenStream {
    if !attribute.is_empty() {
        let said = proc_macro2::TokenStream::from(attribute);
        return syn::Error::new(said.span(), "`#[editor_only]` takes nothing")
            .to_compile_error()
            .into();
    }

    let written = parse_macro_input!(item as ItemFn);
    let name = written.sig.ident.to_string();
    in_the_editor(&written, parse_quote!({ crate::refused_in_a_built_game(#name) }))
        .unwrap_or_else(syn::Error::into_compile_error)
        .into()
}

/// Marks an `abyss_*` entry point the editor alone shows anything of, which does nothing in a
/// game's executable; see the crate's notes. Built without the editor, it succeeds, from
/// `abyss_ffi::nothing_in_a_built_game`.
#[proc_macro_attribute]
pub fn nothing_in_a_built_game(attribute: TokenStream, item: TokenStream) -> TokenStream {
    if !attribute.is_empty() {
        let said = proc_macro2::TokenStream::from(attribute);
        return syn::Error::new(said.span(), "`#[nothing_in_a_built_game]` takes nothing")
            .to_compile_error()
            .into();
    }

    let written = parse_macro_input!(item as ItemFn);
    in_the_editor(&written, parse_quote!({ crate::nothing_in_a_built_game() }))
        .unwrap_or_else(syn::Error::into_compile_error)
        .into()
}

/// `written` as the editor's build has it, and as a game's executable has it: its body `built`.
fn in_the_editor(written: &ItemFn, built: syn::Block) -> syn::Result<proc_macro2::TokenStream> {
    let built = refusing(written, built)?;
    Ok(quote! {
        #[cfg(feature = "editor")]
        #written

        #[cfg(not(feature = "editor"))]
        #built
    })
}

/// Marks an `abyss_*` entry point as one of the engine module named, `#[module("audio")]`; see the
/// crate's notes. Built without the module - the feature of its name - it fails as
/// `AbyssError::LeftOutOfBuild` says, from `abyss_ffi::left_out_of_the_build`.
#[proc_macro_attribute]
pub fn module(attribute: TokenStream, item: TokenStream) -> TokenStream {
    let named = parse_macro_input!(attribute as syn::LitStr);
    let written = parse_macro_input!(item as ItemFn);
    match of_module(&named.value(), &written) {
        Ok(both) => both.into(),
        Err(why) => why.to_compile_error().into(),
    }
}

/// Marks an `abyss_*` entry point as a leaf, one C# calls without .NET's GC transition; see the
/// crate's notes and `abyss_core::leaf` for what one may do.
#[proc_macro_attribute]
pub fn leaf(attribute: TokenStream, item: TokenStream) -> TokenStream {
    if !attribute.is_empty() {
        let said = proc_macro2::TokenStream::from(attribute);
        return syn::Error::new(said.span(), "`#[leaf]` takes nothing").to_compile_error().into();
    }

    let written = parse_macro_input!(item as ItemFn);
    as_leaf(written).to_token_stream().into()
}

/// `written` with its body run as a leaf's.
fn as_leaf(mut written: ItemFn) -> ItemFn {
    let body = &written.block;
    *written.block = parse_quote!({
        let _leaf = ::abyss_core::leaf::Running::now();
        #body
    });
    written
}

/// An entry point of `module` as both builds have it: as written with the module, refusing without.
fn of_module(module: &str, written: &ItemFn) -> syn::Result<proc_macro2::TokenStream> {
    let name = written.sig.ident.to_string();
    let refusing =
        refusing(written, parse_quote!({ crate::left_out_of_the_build(#name, #module) }))?;
    Ok(quote! {
        #[cfg(feature = #module)]
        #written

        #[cfg(not(feature = #module))]
        #refusing
    })
}

/// `written` as a build without what it does has it: its arguments unnamed, its pointers to nothing
/// in particular, and its body `refusal`.
fn refusing(written: &ItemFn, refusal: syn::Block) -> syn::Result<ItemFn> {
    let returns_status = matches!(
        &written.sig.output,
        ReturnType::Type(_, returned) if matches!(&**returned, Type::Path(path) if path.path.is_ident("i32"))
    );
    if !returns_status {
        return Err(syn::Error::new(
            written.sig.span(),
            "an entry point left out of a build returns an `i32` status, which its refusal is said in",
        ));
    }

    let mut refusing = written.clone();
    for input in &mut refusing.sig.inputs {
        let FnArg::Typed(typed) = input else {
            return Err(syn::Error::new(input.span(), "an entry point takes no `self`"));
        };
        *typed.pat = Pat::Wild(PatWild { attrs: Vec::new(), underscore_token: Default::default() });
        untyped(&mut typed.ty);
    }

    *refusing.block = refusal;
    Ok(refusing)
}

/// A pointer made one to `c_void`, however many pointers deep; anything else as it is.
fn untyped(written: &mut Type) {
    if let Type::Ptr(pointer) = written {
        match &mut *pointer.elem {
            Type::Ptr(_) => untyped(&mut pointer.elem),
            elem => *elem = parse_quote!(::core::ffi::c_void),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A leaf is the same entry point, its body run with the leaf marked first; its attributes,
    /// documentation and signature as written.
    #[test]
    fn a_leaf_runs_its_body_marked() {
        let written: ItemFn = parse_quote! {
            /// Reads the world's structural version.
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_world_version(world: *mut AbyssWorldHandle, out: *mut u64) -> i32 {
                guard(|| version(world, out))
            }
        };
        let expected: ItemFn = parse_quote! {
            /// Reads the world's structural version.
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_world_version(world: *mut AbyssWorldHandle, out: *mut u64) -> i32 {
                let _leaf = ::abyss_core::leaf::Running::now();
                {
                    guard(|| version(world, out))
                }
            }
        };

        assert_eq!(
            as_leaf(written).to_token_stream().to_string(),
            expected.to_token_stream().to_string()
        );
    }

    /// The same entry point refusing: its attributes and documentation kept, its arguments unnamed
    /// and its pointers to `c_void`, a pointer to a pointer one to a pointer still, the rest of its
    /// arguments as they are, and its body the refusal naming it.
    #[test]
    fn an_entry_point_refuses_as_itself() {
        let written: ItemFn = parse_quote! {
            /// Imports a texture.
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_texture_import(
                source: *const c_char,
                largest: u32,
                out: *mut abyss_core::texture::ImportedTexture,
                out_world: *mut *mut AbyssWorldHandle,
            ) -> i32 {
                guard(|| abyss_core::texture::import(source))
            }
        };
        let expected: ItemFn = parse_quote! {
            /// Imports a texture.
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_texture_import(
                _: *const ::core::ffi::c_void,
                _: u32,
                _: *mut ::core::ffi::c_void,
                _: *mut *mut ::core::ffi::c_void,
            ) -> i32 {
                crate::refused_in_a_built_game("abyss_texture_import")
            }
        };

        let refused = refusing(
            &written,
            parse_quote!({ crate::refused_in_a_built_game("abyss_texture_import") }),
        )
        .expect("an entry point refuses");
        assert_eq!(refused.to_token_stream().to_string(), expected.to_token_stream().to_string());
    }

    /// An entry point that does nothing in a built game is as written for the editor, and otherwise
    /// the same entry point succeeding, its arguments unnamed.
    #[test]
    fn an_entry_point_does_nothing_without_the_editor() {
        let written: ItemFn = parse_quote! {
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_world_forget_scene_drawing(world: *mut AbyssWorldHandle, name: *const c_char) -> i32 {
                forget(world, name)
            }
        };
        let expected = quote! {
            #[cfg(feature = "editor")]
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_world_forget_scene_drawing(world: *mut AbyssWorldHandle, name: *const c_char) -> i32 {
                forget(world, name)
            }

            #[cfg(not(feature = "editor"))]
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_world_forget_scene_drawing(_: *mut ::core::ffi::c_void, _: *const ::core::ffi::c_void) -> i32 {
                crate::nothing_in_a_built_game()
            }
        };

        let both = in_the_editor(&written, parse_quote!({ crate::nothing_in_a_built_game() }))
            .expect("an entry point does nothing");
        assert_eq!(both.to_string(), expected.to_string());
    }

    /// An entry point of a module is as written where its feature is on, and otherwise refuses,
    /// naming itself and the module.
    #[test]
    fn a_modules_entry_point_refuses_without_it() {
        let written: ItemFn = parse_quote! {
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_audio_play(world: *mut AbyssWorldHandle, volume: f32) -> i32 {
                play(world, volume)
            }
        };
        let expected = quote! {
            #[cfg(feature = "audio")]
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_audio_play(world: *mut AbyssWorldHandle, volume: f32) -> i32 {
                play(world, volume)
            }

            #[cfg(not(feature = "audio"))]
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn abyss_audio_play(_: *mut ::core::ffi::c_void, _: f32) -> i32 {
                crate::left_out_of_the_build("abyss_audio_play", "audio")
            }
        };

        let both = of_module("audio", &written).expect("an entry point of a module");
        assert_eq!(both.to_string(), expected.to_string());
    }

    /// One returning anything but a status has nothing to say its refusal in, and is not taken.
    #[test]
    fn only_an_entry_point_returning_a_status_is_taken() {
        for written in [
            parse_quote! { pub extern "C" fn abyss_version() -> u32 { 1 } },
            parse_quote! { pub extern "C" fn abyss_forget(world: *mut c_void) {} },
        ] {
            let Err(why) = refusing(&written, parse_quote!({ 0 })) else {
                panic!("{} is taken", written.sig.ident);
            };
            assert!(why.to_string().contains("`i32` status"), "{why}");
        }
    }
}
