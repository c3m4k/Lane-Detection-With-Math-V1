cmake_minimum_required(VERSION 3.18 FATAL_ERROR)
project(yolop_arge)

# C++ Standardını Belirle (LibTorch için C++17 şarttır)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# OpenCV ve Torch Paketlerini Bul
find_package(OpenCV REQUIRED)
find_package(Torch REQUIRED)

# Başlık (Include) Dizinlerini Ekle
include_directories(${OpenCV_INCLUDE_DIRS})
include_directories(${TORCH_INCLUDE_DIRS})

add_executable(yolop_arge main.cpp)

# Windows (MSVC) Derleyicisi İçin Gerekli Torch Bayrakları
if(MSVC)
    set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} ${TORCH_CXX_FLAGS}")
endif()

# Kütüphaneleri Projeye Bağla
target_link_libraries(yolop_arge PRIVATE ${OpenCV_LIBS} ${TORCH_LIBRARIES})

# ==========================================
# LIBTORCH DLL DOSYALARINI OTOMATİK KOPYALAMA
# ==========================================
if(MSVC)
    # LibTorch dizinindeki tüm .dll dosyalarını bul ve çıktı klasörüne kopyala
    file(GLOB TORCH_DLLS "${TORCH_INSTALL_PREFIX}/lib/*.dll")
    
    add_custom_command(TARGET yolop_arge POST_BUILD
        COMMAND ${CMAKE_COMMAND} -E copy_if_newer
        ${TORCH_DLLS}
        $<TARGET_FILE_DIR:yolop_arge>
    )
    message(STATUS "LibTorch DLL add.")
endif()