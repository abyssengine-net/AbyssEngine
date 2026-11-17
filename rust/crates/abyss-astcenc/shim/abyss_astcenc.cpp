// The engine's entry points into ARM's ASTC encoder: a context made for one block size, profile
// and quality, a level of four bytes a texel compressed with it, and blocks decoded back into
// texels, as plain C a Rust crate declares by hand. Each fills astcenc's own structures from what
// it is given, so the crate never mirrors their layouts (astcenc/Source/astcenc.h), which a
// release of astcenc is free to change.

#include <cstddef>
#include <cstdint>

#include "astcenc.h"

namespace
{
	// Four bytes a texel, red, green, blue and alpha, in the order the texel holds them.
	const astcenc_swizzle rgba { ASTCENC_SWZ_R, ASTCENC_SWZ_G, ASTCENC_SWZ_B, ASTCENC_SWZ_A };

	astcenc_image image_of(uint8_t* texels, unsigned int width, unsigned int height, void** slice)
	{
		*slice = texels;
		astcenc_image image {};
		image.dim_x = width;
		image.dim_y = height;
		image.dim_z = 1;
		image.data_type = ASTCENC_TYPE_U8;
		image.data = slice;
		return image;
	}
}

extern "C"
{
	// A context compressing blocks `block_x` by `block_y` at `quality`, 0 to 100 as astcenc's
	// presets name it, for one thread: colors sRGB-encoded where `srgb` is not 0. `flags` are
	// astcenc's ASTCENC_FLG_* bits. Null where astcenc refuses, its error written to `error`.
	astcenc_context* abyss_astc_encoder(
		unsigned int block_x,
		unsigned int block_y,
		int srgb,
		float quality,
		unsigned int flags,
		int* error)
	{
		astcenc_config config {};
		astcenc_profile profile = srgb ? ASTCENC_PRF_LDR_SRGB : ASTCENC_PRF_LDR;
		astcenc_error status = astcenc_config_init(profile, block_x, block_y, 1, quality, flags, &config);
		astcenc_context* context = nullptr;
		if (status == ASTCENC_SUCCESS)
		{
			status = astcenc_context_alloc(&config, 1, &context, nullptr);
		}

		*error = status;
		return status == ASTCENC_SUCCESS ? context : nullptr;
	}

	// A level `width` by `height`, four bytes a texel, compressed by `context` into `out`, which
	// holds `out_len` bytes: sixteen a block, each block whole. Its texels are only read.
	int abyss_astc_encode(
		astcenc_context* context,
		const uint8_t* texels,
		unsigned int width,
		unsigned int height,
		uint8_t* out,
		size_t out_len)
	{
		void* slice = nullptr;
		astcenc_image image = image_of(const_cast<uint8_t*>(texels), width, height, &slice);
		astcenc_error status = astcenc_compress_image(context, &image, &rgba, out, out_len, 0);
		if (status == ASTCENC_SUCCESS)
		{
			status = astcenc_compress_reset(context);
		}

		return status;
	}

	// Blocks `block_x` by `block_y` of a level `width` by `height`, `len` bytes of them, decoded
	// into `texels`, four bytes a texel, as a GPU decodes them: sRGB-encoded where `srgb` is not 0.
	int abyss_astc_decode(
		unsigned int block_x,
		unsigned int block_y,
		int srgb,
		const uint8_t* data,
		size_t len,
		unsigned int width,
		unsigned int height,
		uint8_t* texels)
	{
		astcenc_config config {};
		astcenc_profile profile = srgb ? ASTCENC_PRF_LDR_SRGB : ASTCENC_PRF_LDR;
		astcenc_error status = astcenc_config_init(profile, block_x, block_y, 1, ASTCENC_PRE_FASTEST, ASTCENC_FLG_DECOMPRESS_ONLY, &config);
		astcenc_context* context = nullptr;
		if (status == ASTCENC_SUCCESS)
		{
			status = astcenc_context_alloc(&config, 1, &context, nullptr);
		}

		if (status == ASTCENC_SUCCESS)
		{
			void* slice = nullptr;
			astcenc_image image = image_of(texels, width, height, &slice);
			status = astcenc_decompress_image(context, data, len, &image, &rgba, 0);
		}

		astcenc_context_free(context);
		return status;
	}

	// What a context made by abyss_astc_encoder held, given back. Null is nothing to give back.
	void abyss_astc_free(astcenc_context* context)
	{
		astcenc_context_free(context);
	}

	// What an error astcenc returned means, in its own words.
	const char* abyss_astc_error(int error)
	{
		return astcenc_get_error_string(static_cast<astcenc_error>(error));
	}
}
