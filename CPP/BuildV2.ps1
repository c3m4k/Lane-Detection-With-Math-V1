$ErrorActionPreference="Stop"
$env:TORCH_CUDA_ARCH_LIST="8.6"
cmake -S $PSScriptRoot -B "$PSScriptRoot/build" -G "Visual Studio 17 2022" "-DOpenCV_DIR=$env:USERPROFILE/Downloads/opencv/build" "-DTorch_DIR=$env:USERPROFILE/Downloads/libtorch/share/cmake/Torch" "-DCMAKE_POLICY_VERSION_MINIMUM=3.5" "-DCMAKE_CUDA_ARCHITECTURES=86"
if($LASTEXITCODE){exit $LASTEXITCODE}
cmake --build "$PSScriptRoot/build" --config Release
exit $LASTEXITCODE
