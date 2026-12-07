# Task V200-22: cross-builds one buildbot-era libretro core (mGBA, SameBoy, gpSP or Gambatte) for win-x64 with mingw-w64,
# fully static so the DLL needs no libgcc/libstdc++/winpthread DLLs next to it. Same base and toolchain as
# tools/docker/melonds/Dockerfile. Built by tools/win/build-core.ps1, which clones the commit pinned in tools/core-pins.json on
# the HOST and passes it as the build context: Norton's TLS scanning on this laptop breaks HTTPS inside containers (apt over
# plain http still works), so the container never fetches from GitHub itself.
#
# Build args:
#   CORE      mgba | sameboy | gpsp | gambatte
#   GIT_SHORT the 7-character commit the version string carries (the container has no git; each core's makefile would
#             otherwise ask git and print "unknown"), so the rebuilt dll reports the same version as the buildbot one
#   GIT_REV   mGBA only: the commit count in its version string ("0.11-<GIT_REV>-<GIT_SHORT>")
#   GIT_COMMIT mGBA only: the full 40-character pinned commit (mGBA's gitCommit)
#
# Per-core quirks (V200-22 scout risk 3):
#   mgba      CMake, not make (the libretro/mgba CI recipe: -DLIBMGBA_ONLY=ON -DBUILD_LIBRETRO=ON). The GIT_* values are
#             written into the top of version.cmake, not passed as -D: the ALL target mgba-version-info reruns
#             version.cmake with cmake -P at build time, which sees no -D cache values and would rewrite version.c as
#             "0.11.0" / "(unknown)".
#   sameboy   make -C libretro. Boot ROMs come from the repo's own BootROMs/prebuilt (SameBoy's open-source boot ROMs, as
#             its .gitlab-ci.yml does), so rgbds is not needed; the makefile turns them into C with hexdump (bsdextrautils).
#   gpsp      make platform=win selects the x86 dynarec with the mmap JIT cache (the makefile's Windows block); its
#             LDFLAGS := resets the environment, so -static rides on CC.
#   gambatte  make -f Makefile.libretro platform=win (the makefile calls bc).
# Base pinned by digest (docker inspect debian:bookworm-slim, 14 Nov 2026) so no build pulls a floating tag. The apt packages
# stay unpinned, as in tools/docker/melonds (Debian bookworm is a stable release: security fixes only).
FROM debian:bookworm-slim@sha256:3783cc01769c7b2b1b83a5c5ad96c815348e28ed7da68e2e3687004faa906251
RUN apt-get update \
 && apt-get install -y --no-install-recommends make cmake bc bsdextrautils binutils-mingw-w64-x86-64 \
      g++-mingw-w64-x86-64-posix gcc-mingw-w64-x86-64-posix \
 && rm -rf /var/lib/apt/lists/*
ARG CORE
ARG GIT_SHORT
ARG GIT_REV=0
ARG GIT_COMMIT
COPY . /src/core
WORKDIR /src/core
ENV CC=x86_64-w64-mingw32-gcc-posix CXX=x86_64-w64-mingw32-g++-posix
RUN set -e; \
    case "$CORE" in \
      mgba) \
        echo "$GIT_COMMIT" | grep -Eq '^[0-9a-f]{40}$' || { echo "mgba needs GIT_COMMIT (40 hex)" >&2; exit 2; }; \
        { printf 'set(SKIP_GIT ON)\nset(GIT_COMMIT %s)\nset(GIT_COMMIT_SHORT %s)\nset(GIT_REV %s)\nset(GIT_BRANCH master)\n' \
            "$GIT_COMMIT" "$GIT_SHORT" "$GIT_REV"; cat version.cmake; } > version.cmake.new; \
        mv version.cmake.new version.cmake; \
        cmake -S . -B build -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_BUILD_TYPE=Release \
          -DCMAKE_C_COMPILER=$CC -DCMAKE_CXX_COMPILER=$CXX -DCMAKE_RC_COMPILER=x86_64-w64-mingw32-windres \
          -DCMAKE_SHARED_LINKER_FLAGS="-static -static-libgcc" \
          -DLIBMGBA_ONLY=ON -DBUILD_LIBRETRO=ON \
        && cmake --build build -j8 ;; \
      sameboy) \
        LDFLAGS=-static make -C libretro -j8 platform=win CC="$CC" \
          BOOTROMS_DIR=/src/core/BootROMs/prebuilt GIT_VERSION="\" $GIT_SHORT\"" ;; \
      gpsp) \
        make -j8 platform=win CC="$CC -static" CXX="$CXX -static" GIT_VERSION="\"$GIT_SHORT\"" ;; \
      gambatte) \
        LDFLAGS=-static make -f Makefile.libretro -j8 platform=win CC="$CC" CXX="$CXX" GIT_VERSION="\" $GIT_SHORT\"" ;; \
      *) echo "unknown CORE '$CORE'" >&2; exit 2 ;; \
    esac; \
    dll=$(find /src/core -name "*${CORE}_libretro.dll" -type f | head -n 1); \
    test -n "$dll" || { echo "no ${CORE}_libretro.dll produced" >&2; exit 3; }; \
    cp "$dll" /${CORE}_libretro.dll; \
    if x86_64-w64-mingw32-objdump -p /${CORE}_libretro.dll | grep -i "DLL Name" | grep -Ei "libgcc|libstdc|winpthread"; then \
      echo "not static: the dll imports a mingw runtime DLL" >&2; exit 4; fi; \
    ls -l /${CORE}_libretro.dll
# Shell form so $CORE expands; ENV keeps the build arg for the run step.
ENV CORE=${CORE}
CMD cp /${CORE}_libretro.dll /out/
