# Task V13-2: cross-builds the Azahar libretro core (azahar_libretro.dll, win-x64) exactly the way Azahar's own CI does
# (.github/workflows/libretro.yml "libretro-windows": MXE static mingw12 image, -DENABLE_LIBRETRO=ON -DENABLE_LTO=OFF,
# Ninja, target citra_libretro). Driven by tools/win/build-azahar.ps1, which clones the pinned tag + submodules on the
# host and passes it as the build context: Norton's TLS scanning on this laptop breaks HTTPS inside containers, so the
# container never fetches from GitHub itself. The image is pinned by digest (tools/DOWNLOADS.md).
# The compile runs as the container's CMD (not a RUN step) so the script can poll it in short steps and a restarted
# container (docker start) continues incrementally from its own build/ folder.
FROM reallibretroretroarch/libretro-build-mxe-win-cross-cores@sha256:eadf31dfb43535fc5c045b4eb92b131d0fc5b67bbb8ed9d0ff5d46507bded9c4
ARG GIT_COMMIT
ARG GIT_TAG
COPY . /src/azahar
WORKDIR /src/azahar
# GIT-COMMIT/GIT-TAG stand in for .git (excluded from the context): GenerateBuildInfo.cmake reads them for the version.
RUN printf '%s\n' "$GIT_COMMIT" > GIT-COMMIT && printf '%s\n' "$GIT_TAG" > GIT-TAG
CMD ["bash", "-lc", "x86_64-w64-mingw32.static-cmake -DENABLE_LIBRETRO=ON -DENABLE_TESTS=OFF -DENABLE_LTO=OFF -G Ninja . -B build > build.log 2>&1 && x86_64-w64-mingw32.static-cmake --build build --target citra_libretro --config Release -j 16 >> build.log 2>&1 && x86_64-w64-mingw32.static-strip -s build/bin/Release/azahar_libretro.dll && ls -l build/bin/Release/azahar_libretro.dll >> build.log"]
