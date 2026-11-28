/*
 * The math calls Rust's standard library makes of libm whose newest versions are newer than glibc
 * 2.34 (glibc_floor.h): f64::hypot, f32::hypot and f32's %, defined here, hidden, for the engine's
 * library and a game's executable, each calling the call's first version. Defined, a call is not
 * taken from libm at the version the glibc the engine was built with has, which pinning it in Rust
 * cannot do. Built on Linux with glibc alone (build.rs), and linked whole, so every crate's call
 * is to these, whatever order the linker reads them in.
 *
 * Not with glibc_floor.h, whose pins would make these definitions glibc's versions themselves.
 */

/* The first versions, by names of their own. */
double abyss_first_hypot(double x, double y);
float abyss_first_hypotf(float x, float y);
float abyss_first_fmodf(float x, float y);

#if defined(__x86_64__)
__asm__(".symver abyss_first_hypot,hypot@GLIBC_2.2.5");
__asm__(".symver abyss_first_hypotf,hypotf@GLIBC_2.2.5");
__asm__(".symver abyss_first_fmodf,fmodf@GLIBC_2.2.5");
#elif defined(__aarch64__)
__asm__(".symver abyss_first_hypot,hypot@GLIBC_2.17");
__asm__(".symver abyss_first_hypotf,hypotf@GLIBC_2.17");
__asm__(".symver abyss_first_fmodf,fmodf@GLIBC_2.17");
#endif

#define HIDDEN __attribute__((visibility("hidden")))

HIDDEN double hypot(double x, double y) { return abyss_first_hypot(x, y); }
HIDDEN float hypotf(float x, float y) { return abyss_first_hypotf(x, y); }
HIDDEN float fmodf(float x, float y) { return abyss_first_fmodf(x, y); }
