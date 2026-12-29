

add_library (tcc SHARED tinycc.c)
target_include_directories(tcc PRIVATE "./include")
target_include_directories(tcc PRIVATE "../3rd/tinycc")  # generated config.h
if(NOT (ANDROID AND CMAKE_CROSSCOMPILING))
    # libtcc1.a is produced by running the target-architecture TCC compiler,
    # which cannot execute on the host during an Android cross build. DCCM
    # only assembles in-memory trampolines with -nostdlib, so libtcc1.a is not
    # required on Android.
    add_dependencies(tcc tcc1)
endif()
SET_TARGET_PROPERTIES(tcc PROPERTIES
        RUNTIME_OUTPUT_DIRECTORY ${DCCM_OUTPUT_DIR}
        LIBRARY_OUTPUT_DIRECTORY ${DCCM_OUTPUT_DIR}
        CXX_STANDARD 17
        CXX_STANDARD_REQUIRED YES
        CXX_EXTENSIONS NO
        OUTPUT_NAME "libtcc"
        PREFIX "")
