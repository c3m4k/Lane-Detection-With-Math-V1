@echo off
setlocal
set TORCH_CUDA_ARCH_LIST=8.6
cmake -S "%~dp0." -B "%~dp0build" -G "Visual Studio 17 2022" "-DOpenCV_DIR=%USERPROFILE%/Downloads/opencv/build" "-DTorch_DIR=%USERPROFILE%/Downloads/libtorch/share/cmake/Torch" -DCMAKE_POLICY_VERSION_MINIMUM=3.5 -DCMAKE_CUDA_ARCHITECTURES=86
if errorlevel 1 exit /b 1
cmake --build "%~dp0build" --config Release
