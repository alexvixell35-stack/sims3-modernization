#!/usr/bin/env bash
# Static stability audit of native/ts3native (docs/942): clang-tidy (this folder's .clang-tidy), cppcheck and
# CodeQL C++ (build-mode none plus this folder's queries). Usage: run-nataudit.sh OUTDIR [tidy|cppcheck|codeql|fmt|all]
# Tools: LLVM clang-cl/clang-tidy (LLVM 23), cppcheck 2.22, CodeQL 2.27, MSVC headers from xwin. Nothing here builds
# or runs the asi; MSVC CI stays the build of record.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../../.." && pwd)"
src="$repo/native/ts3native"
out="${1:?outdir}"; what="${2:-all}"
mkdir -p "$out"
LLVM="${LLVM:-$HOME/.local/opt/llvm/bin}"
TIDY="${TIDY:-$LLVM/clang-tidy}"
CPPCHECK="${CPPCHECK:-$(command -v cppcheck || echo "$HOME/.local/share/venvs/ts3/bin/cppcheck")}"
CODEQL="${CODEQL:-$HOME/.local/opt/codeql/codeql}"
X="${XWIN:-$HOME/.local/opt/xwin}"
flags="$("$here/compile_flags.sh")"
# compile database: the asi (Steam table and /DTS3A_TABLE), the selftest, and every standalone host test
{
  echo '['
  first=1
  for spec in "ts3native.cpp|" "ts3native.cpp|/DTS3A_TABLE" "selftest.cpp|" $(cd "$src" && ls *-test.cpp | sed 's/$/|/'); do
    f="${spec%%|*}"; d="${spec#*|}"
    [ $first = 1 ] || echo ','; first=0
    printf '{"directory":"%s","file":"%s","command":"%s/clang-cl %s %s /c %s"}' "$src" "$src/$f" "$LLVM" "$flags" "$d" "$f"
  done
  echo ']'
} > "$out/compile_commands.json"
if [ "$what" = all ] || [ "$what" = tidy ]; then
  for f in ts3native.cpp selftest.cpp; do
    "$TIDY" -p "$out" --config-file="$here/.clang-tidy" "$src/$f" > "$out/tidy-${f%.cpp}.txt" 2>"$out/tidy-${f%.cpp}.err" || true
  done
fi
if [ "$what" = all ] || [ "$what" = cppcheck ]; then
  # per file, not the unity TU: cppcheck stops a TU at the first construct it cannot parse (naked __asm stubs, e.g.
  # routegate.cpp RG_STUB), so a unity run would lose everything after it. Unknown cross-file names are tolerated.
  (cd "$src" && "$CPPCHECK" -j4 --enable=warning,portability,performance --inconclusive --platform=win32A --library=windows \
    --std=c++17 -D_WIN32 -D_M_IX86 -D_MSC_VER=1930 --max-configs=1 --suppress=missingIncludeSystem \
    --suppress=unknownMacro --template='{file}:{line}:{column}: {severity}: {message} [{id}]' \
    *.cpp *-core.h) > "$out/cppcheck.txt" 2>&1 || true
fi
if [ "$what" = all ] || [ "$what" = codeql ]; then
  # Traced build, not build-mode none: none extracts each feature .cpp alone (they only compile inside the unity
  # ts3native.cpp), so most bodies failed to parse. The tracer does not know clang-cl on Linux, so the clang++ driver
  # is used with the MSVC target and MS extensions (same parse as clang-cl; nothing is linked).
  g="--target=i686-pc-windows-msvc -fms-extensions -fms-compatibility -fasm-blocks -fexceptions -fcxx-exceptions -std=c++17 -D_MT"
  g="$g -isystem $X/crt/include -isystem $X/sdk/include/ucrt -isystem $X/sdk/include/um -isystem $X/sdk/include/shared"
  mkdir -p "$out/obj"
  cat > "$out/codeql-build.sh" <<EOB
#!/bin/bash
cd "$src"
"$LLVM/clang++" $g -c ts3native.cpp -o "$out/obj/a.o"
"$LLVM/clang++" $g -c selftest.cpp -o "$out/obj/s.o"
EOB
  chmod +x "$out/codeql-build.sh"
  "$CODEQL" database create "$out/db" --language=cpp --command="$out/codeql-build.sh" --source-root="$src" --threads=4 \
    --overwrite > "$out/codeql-create.log" 2>&1
  (cd "$here/codeql" && "$CODEQL" pack install . > /dev/null)
  "$CODEQL" database analyze "$out/db" --format=csv --output="$out/codeql-std.csv" --threads=4 \
    codeql/cpp-queries:codeql-suites/cpp-security-and-quality.qls > "$out/codeql-std.log" 2>&1 || true
  "$CODEQL" database analyze "$out/db" --format=csv --output="$out/codeql-nat.csv" --threads=4 \
    "$here/codeql" > "$out/codeql-nat.log" 2>&1 || true
fi
if [ "$what" = all ] || [ "$what" = fmt ]; then
  # printf-style checks for our own variadic loggers (Log, SFmt, CrPut, ...): a scratch copy gets
  # __attribute__((format(printf, i, i+1))) on every "const char* fmt, ...)" function, then clang -Wformat
  rm -rf "$out/fmt" && cp -r "$src" "$out/fmt"
  python3 -I "$here/fmt-annotate.py" "$out/fmt"
  for f in ts3native.cpp "ts3native.cpp /DTS3A_TABLE" selftest.cpp; do
    (cd "$out/fmt" && "$LLVM/clang-cl" $flags /Zs -Wformat $f 2>&1) | grep -E 'warning: .*\[-Wformat' || true
  done | sort -u > "$out/fmt.txt"
fi
echo "done $out"
