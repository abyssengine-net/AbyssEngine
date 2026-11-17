//! # abyss-macros
//!
//! `#[editor_only]`, which `abyss-ffi` marks each entry point with that only the editor calls: one
//! that imports a model, a texture or a sound, previews an asset, puts a file in the trash, makes a
//! game's icon for its executable, or draws and moves the Scene panel's tools.
//!
//! # One function, two builds
//!
//! The engine is built with its `editor` feature for the library the editor and `dotnet run` load,
//! and without it for a game's executable (see `abyss-player`). With it, a marked function is as it
//! is written. Without it, it is the same entry point, taking the same arguments, that does nothing
//! with them and fails, saying it is the editor's: what it would have done is not in the
//! executable, nor the crates it would have done it with.
//!
//! The entry point is still there because the game's C# still names it. The engine's C# is one
//! assembly for the editor and for a game, and a built game calls the engine's functions directly
//! (.NET's `DirectPInvoke`), so each function it names must be there to link against, whether or not
//! the game ever calls it.
//!
//! What a refusing one's pointers point to is `c_void` rather than what is written: those types are
//! the editor's and not in the build either, and a function that reads nothing it is given is called
//! the same whatever its pointers are said to point to.

use proc_macro::TokenStream;
use quote::quote;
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
    match refusing(&written) {
        Ok(refusing) => quote! {
            #[cfg(feature = "editor")]
            #written

            #[cfg(not(feature = "editor"))]
            #refusing
        }
        .into(),
        Err(why) => why.to_compile_error().into(),
    }
}

/// `written` as a built game has it: its arguments unnamed, its pointers to nothing in particular,
/// and its body the refusal.
fn refusing(written: &ItemFn) -> syn::Result<ItemFn> {
    let returns_status = matches!(
        &written.sig.output,
        ReturnType::Type(_, returned) if matches!(&**returned, Type::Path(path) if path.path.is_ident("i32"))
    );
    if !returns_status {
        return Err(syn::Error::new(
            written.sig.span(),
            "`#[editor_only]` is for an entry point that returns an `i32` status, which its refusal is said in",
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

    let name = written.sig.ident.to_string();
    *refusing.block = parse_quote!({ crate::refused_in_a_built_game(#name) });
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
    use quote::ToTokens;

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

        let refused = refusing(&written).expect("an entry point refuses");
        assert_eq!(refused.to_token_stream().to_string(), expected.to_token_stream().to_string());
    }

    /// One returning anything but a status has nothing to say its refusal in, and is not taken.
    #[test]
    fn only_an_entry_point_returning_a_status_is_taken() {
        for written in [
            parse_quote! { pub extern "C" fn abyss_version() -> u32 { 1 } },
            parse_quote! { pub extern "C" fn abyss_forget(world: *mut c_void) {} },
        ] {
            let Err(why) = refusing(&written) else {
                panic!("{} is taken", written.sig.ident);
            };
            assert!(why.to_string().contains("`i32` status"), "{why}");
        }
    }
}
