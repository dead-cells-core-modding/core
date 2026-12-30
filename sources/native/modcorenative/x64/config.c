#if defined(_M_X64) || defined(__x86_64__)

#include <stdint.h>

/*
 * Runtime configuration shared by the x86-64 stubs with the managed
 * WindowsX64Native / LinuxX64Native backends.
 *
 * Offsets are part of the stub ABI: stubs.S and win64.asm read these fields
 * directly.
 */
struct dccm_x64_config
{
	void* data;                  /* 0  NativeAsmData* */
	void** orig_break_on_trap;   /* 8  &NativeAsmData.orig_break_on_trap */
	void** trap_filter;          /* 16 &NativeAsmData.trap_filter */
	void** return_from_managed;  /* 24 &NativeAsmData.return_from_managed */
	void* pthread_getspecific;   /* 32 Unix only: function pointer */
	uint64_t tls_key;            /* 40 Unix only: pthread key */
};

#if defined(_WIN32)
#define DCCM_EXPORT __declspec(dllexport)
#define DCCM_HIDDEN
#else
#define DCCM_EXPORT __attribute__((visibility("default")))
#define DCCM_HIDDEN __attribute__((visibility("hidden")))
#endif

DCCM_HIDDEN struct dccm_x64_config dccm_x64_config;

DCCM_EXPORT void dccm_x64_configure(
	void* data,
	void** orig_break_on_trap,
	void** trap_filter,
	void** return_from_managed,
	void* pthread_getspecific,
	uint64_t tls_key)
{
	dccm_x64_config.data = data;
	dccm_x64_config.orig_break_on_trap = orig_break_on_trap;
	dccm_x64_config.trap_filter = trap_filter;
	dccm_x64_config.return_from_managed = return_from_managed;
	dccm_x64_config.pthread_getspecific = pthread_getspecific;
	dccm_x64_config.tls_key = tls_key;
}

#endif
