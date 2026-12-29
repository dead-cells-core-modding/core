using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;


namespace Hashlink
{

    [Flags]
    public enum HL_GC_Flags
    {
        GC_PROFILE = 1,
        GC_DUMP_MEM = 2,
        GC_NO_THREADS = 4,
        GC_FORCE_MAJOR = 8,
        GC_PROFILE_MEM = 16
    }
    [Flags]
    public enum HL_Alloc_Flags
    {
        MEM_KIND_DYNAMIC = 0,
        MEM_KIND_RAW = 1,
        MEM_KIND_NOPTR = 2,
        MEM_KIND_FINALIZER = 3,
        MEM_ALIGN_DOUBLE = 128,
        MEM_ZERO = 256
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HLEV_native_resolve_event
    {
        public byte* libName;
        public byte* functionName;
        public void* result;
    }
    public enum TypeKind
    {
        HVOID = 0,
        HUI8 = 1,
        HUI16 = 2,
        HI32 = 3,
        HI64 = 4,
        HF32 = 5,
        HF64 = 6,
        HBOOL = 7,
        HBYTES = 8,
        HDYN = 9,
        HFUN = 10,
        HOBJ = 11,
        HARRAY = 12,
        HTYPE = 13,
        HREF = 14,
        HVIRTUAL = 15,
        HDYNOBJ = 16,
        HABSTRACT = 17,
        HENUM = 18,
        HNULL = 19,
        HMETHOD = 20,
        HSTRUCT = 21,
        HPACKED = 22,
        HGUID = 23,
        // ---------
        HLAST = 23,
        _H_FORCE_INT = 0x7FFFFFFF
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_jit_vreg
    {
        public int stackPos;
        public int size;
        public HL_type* t;
        public nint current;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_type
    {
        public string TypeName {
            get {
                fixed (HL_type* ptr = &this)
                {
                    return new string(HashlinkNative.hl_type_str(ptr));
                }
            }
        }

        public TypeKind kind;

        [StructLayout(LayoutKind.Explicit)]
        public unsafe struct TypeData
        {
            [FieldOffset(0)]
            public char* abs_name;
            [FieldOffset(0)]
            public HL_type_func* func;
            [FieldOffset(0)]
            public HL_type_obj* obj;
            [FieldOffset(0)]
            public HL_type_enum* tenum;
            [FieldOffset(0)]
            public HL_type_virtual* virt;
            [FieldOffset(0)]
            public HL_type* tparam;
        }

        public TypeData data;
        public void** vobj_table;
        public int* mark_bits;

        /// <summary>
        /// Gets the virtual table for the specified type. The table is stored
        /// inline immediately after the <c>hl_type</c> allocation.
        /// </summary>
        public static void** GetVtable( HL_type* t )
        {
            return t->vobj_table != null ? t->vobj_table : (void**)(t + 1);
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_vvirtual
    {
        public HL_type* t;
        public HL_vdynamic* value;
        public HL_vvirtual* next;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_type_virtual
    {
        public HL_obj_field* fields;
        public int nfields;
        // runtime
        public int dataSize;
        public int* indexes;
        public HL_field_lookup* lookup;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_vdynobj
    {
        public HL_type* t;
        public HL_field_lookup* lookup;
        public char* raw_data;
        public void** values;
        public int nfields;
        public int raw_size;
        public int nvalues;
        public HL_vvirtual* virtuals;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_enum
    {
        public HL_type* t;
        public int index;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_enum_construct
    {
        public char* name;
        public int nparams;
        public HL_type** @params;
        public int size;
        public bool hasptr;
        public int* offsets;
        public char** pnames;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_type_enum
    {
        public char* name;
        public int nconstructs;
        public HL_enum_construct* constructs;
        public void** global_value;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_obj_field
    {
        public char* name;
        public HL_type* t;
        public int hashed_name;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_obj_proto
    {
        public char* name;
        public int findex;
        public int pindex;
        public int hashed_name;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_alloc
    {
        public HL_alloc_block* cur;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_module_context
    {
        public HL_alloc alloc;
        public void** functions_ptrs;
        public HL_type** functions_types;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_field_lookup
    {
        public HL_type* t;
        public int hashed_name;
        public int field_index; // negative or zero : index in methods
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_runtime_binding
    {
        public void* ptr;
        public HL_type* closure;
        public int fid;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_runtime_obj
    {
        public HL_type* t;
        // absolute
        public int nfields;
        public int nproto;
        public int size;
        public int nmethods;
        public int nbindings;
        public byte pad_size;
        public byte largest_field;
        public bool hasPtr;
        public void** methods;
        public int* fields_indexes;
        public HL_runtime_binding* bindings;
        public HL_runtime_obj* parent;

        public delegate* unmanaged< HL_vdynamic*, char* > toStringFun;
        public delegate* unmanaged< HL_vdynamic*, HL_vdynamic*, int > compareFun;
        public delegate* unmanaged< HL_vdynamic*, HL_type*, HL_vdynamic* > castFun;
        public delegate* unmanaged< HL_vdynamic*, int, HL_vdynamic* > getFieldFun;

        // relative
        public int nlookup;
        public int ninterfaces;
        public HL_field_lookup* lookup;
        public int* interfaces;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_type_obj
    {
        public int nfields;
        public int nproto;
        public int nbindings;
        public char* name;
        public HL_type* super;
        public HL_obj_field* fields;
        public HL_obj_proto* proto;
        public int* bindings;
        public void** global_value;
        public HL_module_context* m;
        public HL_runtime_obj* rt;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_type_func
    {
        public HL_type** args;
        public HL_type* ret;
        public int nargs;
        // storage for closure
        public HL_type* parent;
        [StructLayout(LayoutKind.Sequential)]
        public struct ClosureType
        {
            public TypeKind kind;
            public void* p;
        }
        public ClosureType closure_type;
        [StructLayout(LayoutKind.Sequential)]
        public struct Closure
        {
            public HL_type** args;
            public HL_type* ret;
            public int nargs;
            public HL_type* parent;
        }
        public Closure closure;
    }
    [StructLayout(LayoutKind.Explicit)]
    public unsafe struct HL_vdynamic
    {
        [FieldOffset(0)]
        public HL_type* type;

        [StructLayout(LayoutKind.Explicit)]
        public struct Value
        {
            [FieldOffset(0)]
            public bool @bool;
            [FieldOffset(0)]
            public byte ui8;
            [FieldOffset(0)]
            public ushort ui16;
            [FieldOffset(0)]
            public int @int;
            [FieldOffset(0)]
            public float @float;
            [FieldOffset(0)]
            public double @double;
            [FieldOffset(0)]
            public byte* bytes;
            [FieldOffset(0)]
            public void* ptr;
            [FieldOffset(0)]
            public long i64;
        }

        [FieldOffset(8)]
        public Value val;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_vstring
    {
        public HL_type* type;
        public char* bytes;
        public int length;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_vclosure
    {
        public HL_type* type;
        public void* fun;
        public int hasValue;
        public int stackCount;
        public void* value;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_debug_infos
    {
        public void* offsets;
        public void* vars;
        public int start;
        public int vars_size;
        public bool large;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_module
    {
        public HL_code* code;
        public int codesize;
        public int globals_size;
        public int* globals_indexes;
        public void* globals_data;
        public void** functions_ptrs;
        public int* functions_indexes;
        public void* jit_code;
        public void* hash;
        public HL_debug_infos* jit_debug;
        public void* jit_ctx;
        public void* hot;
        public void** functions_extern;
        public void* hot_uses;
        public void** hot_code;
        public int* globals_remap;
        public int globals_remap_count;
        public byte debug;
        public HL_module_context ctx;
        public int unwind_table_size;
        public nint* unwind_table;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_native
    {
        public byte* lib;
        public byte* name;
        public HL_type* type;
        public int findex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_function
    {
        public int findex;
        public int nregs;
        public int nops;
        public int @ref;
        public int nassigns;
        public HL_type* type;
        public HL_type** regs;
        public HL_opcode* ops;
        public int* debug;
        public int* assigns;
        public HL_type_obj* obj;

        [StructLayout(LayoutKind.Explicit)]
        public unsafe struct FieldAndRef
        {
            [FieldOffset(0)]
            public char* field;
            [FieldOffset(0)]
            public HL_function* @ref;
        }

        public FieldAndRef field;
        //public HL_function* @refPtr;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_constant
    {
        public int global;
        public int nfields;
        public int* fields;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_alloc_block
    {

        public int size;
        public HL_alloc_block* next;
        public byte* p;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_code
    {
        public int version;
        public int file_size;
        public fixed byte build_id[16];
        public byte* raw_data;
        public int raw_size;
        public int nints;
        public int nfloats;
        public int nstrings;
        public int nbytes;
        public int bytes_size;
        public int ntypes;
        public int nglobals;
        public int nnatives;
        public int nfunctions;
        public int nconstants;
        public int entrypoint;
        public int ndebugfiles;
        public bool hasdebug;
        public int* ints;
        public double* floats;
        public byte** strings;
        public int* strings_lens;
        public byte* bytes;
        public int* bytes_pos;
        public byte** debugfiles;
        public int* debugfiles_lens;
        public char** ustrings;
        public HL_type** types;
        public int* types_vslots;
        public HL_type** globals;
        public HL_native* natives;
        public HL_function* functions;
        public int* lnames;
        public HL_constant* constants;
        public HL_alloc alloc;
        public HL_alloc falloc;
    }

    /// <summary>
    /// Mirrors the platform C <c>jmp_buf</c>.  The size MUST match the
    /// actual <c>sizeof(jmp_buf)</c> so that the managed <c>HL_trap_ctx</c>
    /// has the same field offsets as the native <c>hl_trap_ctx</c>.
    /// A mismatch causes <c>tcheck</c> to read garbage from beyond the
    /// native struct boundary.
    /// </summary>
#if WINDOWS
    // Windows x64 JUMP_BUFFER ranges 240–272 bytes depending on CRT; 256
    // fits the common layouts where XMM registers are excluded.
    [StructLayout(LayoutKind.Explicit, Size = 256, Pack = 16)]
#elif ANDROID && ARM64
    // bionic aarch64 jmp_buf = 256 bytes.
    [StructLayout(LayoutKind.Explicit, Size = 256, Pack = 16)]
#elif LINUX && ARM64
    // glibc aarch64 jmp_buf = 312 bytes.
    [StructLayout(LayoutKind.Explicit, Size = 312, Pack = 16)]
#else
    // glibc x86_64 jmp_buf = 200 bytes (__jmpbuf 64 + mask_was_saved 4 +
    // padding 4 + __saved_mask 128).  musl is similar.
    [StructLayout(LayoutKind.Explicit, Size = 200, Pack = 16)]
#endif
    public struct C_jmpbuf
    {

    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_trap_ctx
    {
        public C_jmpbuf buf;
        public HL_trap_ctx* prev;
        public HL_vdynamic* tcheck;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_gc_threads
    {
        public int count;
        public volatile bool stopping_world;
        public HL_thread_info** threads;
        public void* global_lock;
        public void* exclusive_lock;
        public void* guid_map;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_gc_pheader
    {
        // const
        public void* @base;
        public byte* bmp;
        public int page_size;
        public int page_kind;

        //Reserve
        [StructLayout(LayoutKind.Sequential, Pack = 8, Size = 56)]
        public struct gc_allocator_page_data
        {

        }
        public gc_allocator_page_data alloc;
        public HL_gc_pheader* next_page;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_gc_mstack
    {
        public void** cur;
        public void** end;
        public int size;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_thread_info
    {
        public int thread_id;
        // gc vars
        public volatile int gc_blocking;
        public void* stack_top;
        public void* stack_cur;
        // exception handling
        public HL_trap_ctx* trap_current;
        public HL_trap_ctx* trap_uncaught;
        public HL_vclosure* exc_handler;
        public HL_vdynamic* exc_value;
        public int exc_flags;
        public int exc_stack_count;
        // extra
        public fixed byte thread_name[128];
        public C_jmpbuf gc_regs;
        [InlineArray(256)]
        public struct EXC_STACK_ARRAY
        {
            public nint ptr;
        }
        [InlineArray(64)]
        public struct EXC_STACK_EXTRA_ARRAY
        {
            public nint ptr;
        }
        [InlineArray(32)]
        public struct EXC_BREAK_REGS
        {
            public nint ptr;
        }
        public EXC_STACK_ARRAY exc_stack_trace; //As void* [0x100]
        public void* break_rip;
        public EXC_BREAK_REGS break_regs; //As void* [32]
        public EXC_STACK_EXTRA_ARRAY extra_stack_data; // As void* [64]
        public int extra_stack_size;
        public volatile int gc_ctx_seq;
        public void* gc_ctx_pc;
        public void* gc_ctx_sp;
        public void* gc_ctx_caller_pc;
        public void* gc_ctx_caller_sp;
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_array
    {
        public HL_type* t;
        public HL_type* at;
        public int size;
        public int __pad; // force align on 16 bytes for double
    }
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct HL_setup_t
    {
        public char* file_path;
        public char** sys_args;
        public int sys_nargs;
        public delegate* unmanaged< C_jmpbuf, int, void > throw_jump;
        public delegate* unmanaged< void*, char*, int*, char* > resolve_symbol;
        //public char* (* resolve_symbol) (void* addr, uchar* out, int* outSize);
        public delegate* unmanaged< void**, int, int > capture_stack;
        //public int (* capture_stack) (void** stack, int size);
        public delegate* unmanaged< void**, void**, bool > capture_break_context;
        //public bool (* capture_break_context) (void **rip, void **regs);
        public delegate* unmanaged< byte*, byte > reload_check;
        //public bool (* reload_check) (vbyte* alt_file);
        public delegate* unmanaged< void*, HL_type*, void**, HL_vdynamic*, void* > static_call;
        //public void* (* static_call) (void* fun, hl_type* t, void** args, vdynamic* out);
        public delegate* unmanaged< HL_type*, void* > get_wrapper;
        //public void* (* get_wrapper) (hl_type* t);
        public delegate* unmanaged< int, byte*, int, void > profile_event;
        //public void (* profile_event) (int code, vbyte* data, int len);
        public delegate* unmanaged< void > before_exit;
        //public void (* before_exit) ();
        public delegate* unmanaged< void > vtune_init;
        //public void (* vtune_init) ();
        public delegate* unmanaged< char*, void > load_plugin;
        //public byte (* load_plugin) (pchar* file );
        public delegate* unmanaged< HL_type*, HL_type*, HL_vdynamic* > resolve_type;
        //public vdynamic* (* resolve_type) (hl_type* t, hl_type* gt);
        public byte static_call_ref;
        public int closure_stack_capture;
        public byte is_debugger_enabled;
        public byte is_debugger_attached;
        public delegate* unmanaged< HL_type*, int, int > hot_sync_statics;
        public byte hot_reload;
    }

}
