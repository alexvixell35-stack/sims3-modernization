#!/usr/bin/env bash
# why not TypeScript: it only runs the C++ compilers and the test binaries, as build.cmd does on Windows.
# Builds and runs the offline save merge tests on Linux with g++ (x64, then x86 with -m32 when the multilib is installed), then
# compiles and links the Windows sources with mingw-w64 (both arches, -Wall -Wextra -Werror, not run: nothing Windows runs here).
# -Wshadow stands in for MSVC /W4's C4456/C4457/C4458/C4459 (a name hiding a local, parameter, member or global), which build.cmd's /WX fails on.
# Three warnings are off for the one-line style of these files (several statements a line, {cb} initializers, MSVC pragmas).
# build.cmd stays the Windows build. Argument "compile": only compile; "quick": x64 build and run only (the mutant check).
# Exit 0 = every build passed and every test run had 0 FAIL; a compiler error prints COMPILE FAIL (run-mutants: invalid, not killed).
set -euo pipefail
cd "$(dirname "$0")"
mode="${1:-run}"
flags=(-std=c++17 -O2 -Wall -Wextra -Wshadow -Werror -Wno-misleading-indentation -Wno-unknown-pragmas -Wno-missing-field-initializers -DSAVEMERGE_TEST -D_FILE_OFFSET_BITS=64)
src=(savemerge.cpp verify.cpp test.cpp)
ran=0
# test.cpp's counting operator new/delete wrap malloc: g++ -m32 -O2 takes the inlined pair for a mismatch (false positives)
extra() { if [ "$1" = test.cpp ]; then echo -Wno-mismatched-new-delete -Wno-array-bounds; fi; }
one() {  # $1 = out dir, rest = extra flags
  local out="$1"; shift
  mkdir -p "$out"
  for f in "${src[@]}"; do g++ "${flags[@]}" $(extra "$f") "$@" -c "$f" -o "$out/${f%.cpp}.o" || { echo "COMPILE FAIL $f"; exit 1; }; done
  g++ "$@" -o "$out/savemerge-test" "$out"/savemerge.o "$out"/verify.o "$out"/test.o || { echo "COMPILE FAIL link"; exit 1; }
  if [ "$mode" != compile ]; then echo "== $out"; "$out/savemerge-test"; ran=$((ran + 1)); fi
}
one out-linux64 -m64
if [ "$mode" = quick ]; then echo "build.sh quick: $ran test run(s) passed"; exit 0; fi
if echo 'int main(){}' | g++ -m32 -x c++ - -o /dev/null 2>/dev/null; then one out-linux32 -m32; else echo "== out-linux32: skipped (no g++ -m32 multilib)"; fi
for arch in x86_64 i686; do
  cxx="$arch-w64-mingw32-g++"
  if ! command -v "$cxx" >/dev/null; then echo "== mingw $arch: skipped (no $cxx)"; continue; fi
  mkdir -p "out-mingw-$arch"
  for f in "${src[@]}"; do "$cxx" "${flags[@]}" $(extra "$f") -municode -static -c "$f" -o "out-mingw-$arch/${f%.cpp}.o" || { echo "COMPILE FAIL $arch $f"; exit 1; }; done
  "$cxx" -municode -static -o "out-mingw-$arch/savemerge-test.exe" out-mingw-$arch/*.o -lpsapi
  echo "== mingw $arch: compiled and linked (not run: no Windows here)"
done
echo "build.sh: $ran test run(s) passed"
