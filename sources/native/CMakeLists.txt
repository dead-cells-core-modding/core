
cmake_minimum_required (VERSION 3.20)

project ("native")

SET(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${PROJECT_SOURCE_DIR}/../../bin/core/native/)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_C_STANDARD 11)
set(CMAKE_PLATFORM_NO_VERSIONED_SONAME TRUE)

# ---- Target architecture selection ----
# TARGET_ARCH is provided by the CMake presets (x64 or arm64). Fall back to
# the host processor when unset.
if(NOT DEFINED TARGET_ARCH)
    string(TOLOWER "${CMAKE_SYSTEM_PROCESSOR}" _host_arch_lower)
    if(_host_arch_lower MATCHES "arm64|aarch64")
        set(TARGET_ARCH "arm64")
    elseif(_host_arch_lower MATCHES "amd64|x86_64|x64")
        set(TARGET_ARCH "x64")
    else()
        message(FATAL_ERROR "Unsupported host processor: ${CMAKE_SYSTEM_PROCESSOR}")
    endif()
endif()

string(TOLOWER "${TARGET_ARCH}" _target_arch_lower)

if(_target_arch_lower MATCHES "arm64|aarch64")
    set(ARCH_NAME arm64)
    set(DCCM_ARCH_ARM64 true)
    add_definitions(-DARM64)
    # Keep third-party build scripts (Hashlink, TinyCC, hdlls) on the requested
    # target architecture when TARGET_ARCH and the host differ.
    set(CMAKE_SYSTEM_PROCESSOR "arm64")
elseif(_target_arch_lower MATCHES "amd64|x86_64|x64")
    set(ARCH_NAME x64)
    set(DCCM_ARCH_X64 true)
    add_definitions(-DX64)
    set(CMAKE_SYSTEM_PROCESSOR "x86_64")
else()
    message(FATAL_ERROR "Unsupported TARGET_ARCH: ${TARGET_ARCH}")
endif()

if(WIN32 AND DCCM_ARCH_ARM64)
    message(FATAL_ERROR "Windows ARM64 native builds are not supported yet: the Windows build currently uses x64-only third-party binaries (OpenAL, SDL, TurboJPEG, Discord).")
endif()

if(ANDROID)
    if(NOT ANDROID_ABI STREQUAL "arm64-v8a")
        message(FATAL_ERROR "Android native builds only support arm64-v8a; arm32 (armeabi-v7a) is not supported. Got ANDROID_ABI=${ANDROID_ABI}.")
    endif()
    if(NOT DCCM_ARCH_ARM64)
        message(FATAL_ERROR "Android native builds only support arm64 (TARGET_ARCH=arm64); arm32 is not supported.")
    endif()
endif()

if(WIN32)
set(DCCM_OUTPUT_DIR ${CMAKE_RUNTIME_OUTPUT_DIRECTORY}win-${ARCH_NAME})
add_definitions(-DJIT_CUSTOM_LONGJUMP)
set(DCCM_SHARED_PREFIX "")
elseif(ANDROID)
set(DCCM_OUTPUT_DIR ${CMAKE_RUNTIME_OUTPUT_DIRECTORY}android-${ARCH_NAME})
# Android only extracts native libraries matching lib*.so from the APK.
set(DCCM_SHARED_PREFIX "lib")
else()
set(DCCM_OUTPUT_DIR ${CMAKE_RUNTIME_OUTPUT_DIRECTORY}linux-${ARCH_NAME})
set(DCCM_SHARED_PREFIX "")
endif()

cmake_host_system_information(RESULT CPU_NUMBER_OF_LOGICAL_CORES QUERY NUMBER_OF_LOGICAL_CORES)
add_compile_options($<$<COMPILE_LANGUAGE:C,CXX>:$<$<CXX_COMPILER_ID:MSVC>:/MP${CPU_NUMBER_OF_LOGICAL_CORES}>>)

if(MSVC)

set(WINDOWS_EXPORT_ALL_SYMBOLS true)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreadedDLL")

add_definitions(-D_CRT_SECURE_NO_WARNINGS=1 -DUNICODE -D_UNICODE)
set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} /Zi /MP${CPU_NUMBER_OF_LOGICAL_CORES}")
set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} /Zi /MP${CPU_NUMBER_OF_LOGICAL_CORES}")

add_compile_options($<$<COMPILE_LANGUAGE:C,CXX>:/Ob0> $<$<COMPILE_LANGUAGE:C,CXX>:/INCREMENTAL:NO>)

set(CMAKE_EXE_LINKER_FLAGS "${CMAKE_EXE_LINKER_FLAGS} /DEBUG /OPT:ICF")
set(CMAKE_SHARED_LINKER_FLAGS "${CMAKE_SHARED_LINKER_FLAGS} /DEBUG /OPT:ICF")

else()

add_compile_options(
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-inline>
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-inline-functions-called-once>
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-strict-aliasing>
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-delete-null-pointer-checks>
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-omit-frame-pointer>
    $<$<COMPILE_LANGUAGE:C,CXX>:-fno-optimize-sibling-calls>)

set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} -Wno-incompatible-pointer-types -Wno-int-conversion")

endif()

set(BUILD_TESTING off)
set(WITH_VM on)
set(WITH_DX12 off)
set(WITH_UV off)
set(WITH_UI off)
set(WITH_SSL off)
set(WITH_SQLITE off)
set(WITH_SDL off)
set(WITH_OPENAL off)
set(WITH_FMT off)
set(WITH_DIRECTX off)
set(WITH_VIDEO off)

 
list(APPEND CMAKE_MODULE_PATH
    ${CMAKE_CURRENT_SOURCE_DIR}/hdlls/other/cmake
)

set(BUILD_SHARED_LIBS on)

add_subdirectory ("3rd/hashlink")

include_directories("3rd/hashlink/src")

get_filename_component(HDLLS_INCLUDE "3rd/hashlink/include" ABSOLUTE)

get_target_property(LIBHL_OUTPUT_DIR libhl RUNTIME_OUTPUT_DIRECTORY)

set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${DCCM_OUTPUT_DIR})
set(OUTPUT_DIR ${CMAKE_RUNTIME_OUTPUT_DIRECTORY})

foreach(OUTPUTCONFIG ${CMAKE_CONFIGURATION_TYPES})
    string(TOUPPER ${OUTPUTCONFIG} OUTPUTCONFIG_UPPER)
    set(CMAKE_RUNTIME_OUTPUT_DIRECTORY_${OUTPUTCONFIG_UPPER} ${CMAKE_RUNTIME_OUTPUT_DIRECTORY})
    set(CMAKE_LIBRARY_OUTPUT_DIRECTORY_${OUTPUTCONFIG_UPPER} ${CMAKE_RUNTIME_OUTPUT_DIRECTORY})
    #set(CMAKE_ARCHIVE_OUTPUT_DIRECTORY_${OUTPUTCONFIG_UPPER} ${CMAKE_RUNTIME_OUTPUT_DIRECTORY})
endforeach()

add_subdirectory ("hdlls/libs")
add_subdirectory ("modcorenative")

if(WIN32)

add_subdirectory ("host_lib")

endif()
