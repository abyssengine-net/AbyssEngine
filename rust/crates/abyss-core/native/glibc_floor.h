/*
 * Read before any of the C library's headers by every C and C++ library the engine builds for
 * Linux with glibc (each crate's build.rs passes it with -include), so what is built with a new
 * glibc and GCC loads with glibc 2.34 and GCC 11's C++ library, RHEL 9's: a library asks for each
 * call at the version the glibc it was built with has, and a newer glibc gives some calls newer
 * versions. Pinning a call no file of a library makes adds nothing to it.
 *
 * Binds scanf's and strtol's families to their C99 versions, which every glibc has, where glibc
 * 2.38 and later bind them to C23's (`__isoc23_sscanf`) for C++, whose compiler always defines
 * _GNU_SOURCE. C23's versions differ in reading a 0b prefix, which nothing the engine parses has.
 * glibc's stdio.h and stdlib.h pick C23's versions by `__GLIBC_USE (C2X_STRTOL)`, which features.h
 * sets once (glibc 2.38), and later glibc by `__GLIBC_USE (C23_STRTOL)`; both are cleared after it.
 */
#include <features.h>

#undef __GLIBC_USE_C2X_STRTOL
#define __GLIBC_USE_C2X_STRTOL 0
#undef __GLIBC_USE_C23_STRTOL
#define __GLIBC_USE_C23_STRTOL 0

/*
 * And calls glibc gave new versions to their first: fmodf in 2.38, hypot and hypotf in 2.35. Each
 * pair gives the same result, the new one differing in how an error (an infinity, a remainder by
 * zero) is reported, through errno alone rather than also SVID's matherr, which nothing reads.
 * The first version is glibc's first on each processor: 2.2.5 on x86-64, 2.17 on 64-bit ARM.
 */
#if defined(__x86_64__)
__asm__(".symver fmodf,fmodf@GLIBC_2.2.5");
__asm__(".symver hypot,hypot@GLIBC_2.2.5");
__asm__(".symver hypotf,hypotf@GLIBC_2.2.5");
#elif defined(__aarch64__)
__asm__(".symver fmodf,fmodf@GLIBC_2.17");
__asm__(".symver hypot,hypot@GLIBC_2.17");
__asm__(".symver hypotf,hypotf@GLIBC_2.17");
#endif

/*
 * And, for C++ linked with the system's libstdc++, condition_variable::wait to the version before
 * GCC 12's (GLIBCXX_3.4.30): the two differ only for a thread cancelled with pthread_cancel while it
 * waits, which ends the process with the older one, and nothing the engine builds cancels a thread.
 */
#if defined(__cplusplus)
__asm__(".symver _ZNSt18condition_variable4waitERSt11unique_lockISt5mutexE,_ZNSt18condition_variable4waitERSt11unique_lockISt5mutexE@GLIBCXX_3.4.11");
#endif
