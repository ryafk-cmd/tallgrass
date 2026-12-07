# Task D1-2: cross-builds the libretro melonDS core (melonds_libretro.dll, win-x64) with mingw-w64, fully static so the
# DLL needs no libgcc/libstdc++/winpthread DLLs next to it. Built by tools/win/build-melonds.ps1, which clones the pinned
# commit on the host and passes it as the build context: Norton's TLS scanning on this laptop breaks HTTPS inside
# containers (apt over plain http still works), so the container never fetches from GitHub itself.
FROM debian:bookworm-slim
RUN apt-get update \
 && apt-get install -y --no-install-recommends make g++-mingw-w64-x86-64-posix gcc-mingw-w64-x86-64-posix \
 && rm -rf /var/lib/apt/lists/*
COPY . /src/melonDS
WORKDIR /src/melonDS
RUN LDFLAGS=-static make -j8 platform=win MSYSTEM=MINGW64 \
      CC=x86_64-w64-mingw32-gcc-posix CXX=x86_64-w64-mingw32-g++-posix \
 && ls -l melonds_libretro.dll
CMD ["cp", "/src/melonDS/melonds_libretro.dll", "/out/"]
