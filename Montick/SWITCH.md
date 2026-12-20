# Switch r4 (2026-12-20)

Apply this source overlay to https://descargas.montick.app/update/ppsspp/4/source.zip in its extracted project root. All changed files are included. The original GPL v2 terms and notices apply. The Nintendo Switch client uses the standalone SDL3 target and statically links the Montick adapter using libnx and mbedTLS. The Switch build has manual updates.

Use devkitPro MSYS2 with devkitA64, libnx, switch-tools, switch-mesa, switch-mbedtls, Python 3 and CMake. Follow docs/switch.md to obtain SDL3 from https://github.com/p-sam/SDL at 656b5a746340a038803db61eb07d3ea40fba049f. Set SDL_SWITCH to the absolute path to that checkout and run bash Montick/build-switch.sh. Place Lab/nx/build/PPSSPPSDL.nro, assets/ and Montick/cacert.pem under /switch/ppsspp-montick/ on the SD. The certificate bundle contains only public CA roots. No firmware, keys or games are included.
