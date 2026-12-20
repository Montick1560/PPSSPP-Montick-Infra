#!/usr/bin/env bash
# Run in devkitPro MSYS2 with Python 3 on PATH and SDL_SWITCH pointing to SDL commit
# 656b5a746340a038803db61eb07d3ea40fba049f from https://github.com/p-sam/SDL.
set -eu
cd "$(dirname "$0")/.."
: "${DEVKITPRO:?Use the devkitPro shell}"
: "${SDL_SWITCH:?Set SDL_SWITCH to the absolute path of the SDL3 Switch source}"
jobs=${JOBS:-6}
toolchain=$DEVKITPRO/cmake/Switch.cmake
work=$PWD/Lab/nx
mkdir -p "$work/build"
python Montick/setup.py Montick/client/runtime
python -c "from pathlib import Path; from Montick.stage import stage; stage(Path('Montick/client/runtime'))"
cp Montick/version.cpp.in "$work/build/git-version.cpp"
cmake -S "$SDL_SWITCH" -B "$work/sdl" -DCMAKE_TOOLCHAIN_FILE="$toolchain" -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX="$work/prefix" -DSDL_SHARED=OFF -DSDL_STATIC=ON -DSDL_TESTS=OFF \
  -DSDL_EXAMPLES=OFF -DCMAKE_DISABLE_PRECOMPILE_HEADERS=ON
cmake --build "$work/sdl" -j"$jobs"
cmake --install "$work/sdl"
cmake -S . -B "$work/build" -DCMAKE_TOOLCHAIN_FILE="$toolchain" -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_PREFIX_PATH="$work/prefix" -DSDL3_DIR="$work/prefix/lib/cmake/SDL3" -DUSE_LIBNX=ON \
  -DUSING_X11_VULKAN=OFF -DUSE_WAYLAND_WSI=OFF -DPYTHON_EXECUTABLE="$(command -v python)" \
  -DCMAKE_DISABLE_PRECOMPILE_HEADERS=ON
cmake --build "$work/build" -j"$jobs" --target PPSSPPSDL_nro
