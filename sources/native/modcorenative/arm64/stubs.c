#if defined(__aarch64__) && defined(__ANDROID__)

#include <stdint.h>
#include <stddef.h>

/*
 * Runtime configuration shared by the AArch64 stubs with the managed
 * AndroidArm64Native backend (see ModCore.Native/Platforms/Android).
 *
 * Offsets are part of the stub ABI: stubs.S reads these fields directly.
 */
struct dccm_arm64_config
{
	void* data;                 /* 0  NativeAsmData* */
	void** orig_break_on_trap;  /* 8  &NativeAsmData.orig_break_on_trap */
	void** trap_filter;         /* 16 &NativeAsmData.trap_filter */
	void** return_from_managed; /* 24 &NativeAsmData.return_from_managed */
	void* pthread_getspecific;  /* 32 function pointer */
	uint64_t tls_key;           /* 40 pthread key for NativeThreadLocal */
};

__attribute__((visibility("hidden"))) struct dccm_arm64_config dccm_arm64_config;

void dccm_arm64_configure(
	void* data,
	void** orig_break_on_trap,
	void** trap_filter,
	void** return_from_managed,
	void* pthread_getspecific,
	uint64_t tls_key)
{
	dccm_arm64_config.data = data;
	dccm_arm64_config.orig_break_on_trap = orig_break_on_trap;
	dccm_arm64_config.trap_filter = trap_filter;
	dccm_arm64_config.return_from_managed = return_from_managed;
	dccm_arm64_config.pthread_getspecific = pthread_getspecific;
	dccm_arm64_config.tls_key = tls_key;
}

#endif
