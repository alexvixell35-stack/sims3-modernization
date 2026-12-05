#!/usr/bin/env bash
# Prints the clang-cl flags that parse ts3native like MSVC x86 does (xwin CRT/SDK headers).
# XWIN defaults to ~/.local/opt/xwin; override with XWIN=/path.
X="${XWIN:-$HOME/.local/opt/xwin}"
echo "--target=i686-pc-windows-msvc /W4 /O2 /MT /EHsc -fms-extensions -fms-compatibility -imsvc $X/crt/include -imsvc $X/sdk/include/ucrt -imsvc $X/sdk/include/um -imsvc $X/sdk/include/shared"
