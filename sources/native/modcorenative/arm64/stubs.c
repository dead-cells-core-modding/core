#if defined(__aarch64__) && defined(__ANDROID__)

#include <stdint.h>
#include <stddef.h>
#include <hl.h>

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

static void** dccm_enum_types;
static int dccm_enum_type_count;

__attribute__((visibility("default")))
void dccm_compare_enum_or_value_configure( void** types, int count )
{
	dccm_enum_types = types;
	dccm_enum_type_count = count;
}

static int dccm_is_enum_type( void* type )
{
	int low = 0;
	int high = dccm_enum_type_count - 1;
	while( low <= high )
	{
		int mid = (low + high) >> 1;
		void* current = dccm_enum_types[mid];
		if( current == type )
			return 1;
		if( current < type )
			low = mid + 1;
		else
			high = mid - 1;
	}
	return 0;
}

__attribute__((visibility("default")))
int dccm_compare_enum_or_value( void* a, void* b )
{
	if( a == b )
		return 0;
	if( a == NULL || b == NULL )
		return 1;
	if( hl_is_gc_ptr(a) && hl_is_gc_ptr(b) )
	{
		void* ta = *(void**)a;
		void* tb = *(void**)b;
		if( dccm_is_enum_type(ta) && dccm_is_enum_type(tb) )
			return hl_dyn_compare((vdynamic*)a, (vdynamic*)b);
	}
	return 1;
}

#endif
