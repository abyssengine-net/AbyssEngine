/*
 * Read before any of the C library's headers, on Linux with glibc, so the library loads with an
 * older glibc than it was built with.
 *
 * Binds scanf's and strtol's families to their C99 versions, which every glibc has, where glibc
 * 2.38 and later bind them to C23's (`__isoc23_sscanf`) for C++, whose compiler always defines
 * _GNU_SOURCE. C23's versions differ in reading a 0b prefix, which nothing Dear ImGui parses has.
 *
 * glibc's stdio.h and stdlib.h pick C23's versions by `__GLIBC_USE (C2X_STRTOL)`, which features.h
 * sets once (glibc 2.38, `include/features.h`), and later glibc by `__GLIBC_USE (C23_STRTOL)`; both
 * are cleared after it.
 */
#include <features.h>

#undef __GLIBC_USE_C2X_STRTOL
#define __GLIBC_USE_C2X_STRTOL 0
#undef __GLIBC_USE_C23_STRTOL
#define __GLIBC_USE_C23_STRTOL 0

/*
 * And fmodf, Dear ImGui's ImFmod, to its first version, where glibc 2.38 gave it a new one: both
 * give the same remainder, which IEEE 754 defines exactly, and differ in how one of an infinity or
 * by zero is reported, which Dear ImGui does not read.
 */
#if defined(__x86_64__)
__asm__(".symver fmodf,fmodf@GLIBC_2.2.5");
#elif defined(__aarch64__)
__asm__(".symver fmodf,fmodf@GLIBC_2.17");
#endif
