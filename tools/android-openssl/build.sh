#!/bin/sh
# OpenSSL, and .NET's cryptography over it, for a game built for Android: static libraries a game's
# build links into its libmain.so (dotnet/build/Abyss.Android.targets). .NET's cryptography on
# Android's C library, bionic, is a shim over OpenSSL, which the runtime's own build of it looks for
# on the phone, and Android gives an app none: the first SHA-256, the first HTTPS request, ended the
# game. Linked in, they work as on a desktop.
#
#   ANDROID_NDK_HOME=<the NDK> build.sh <.NET version> <out>
#
# <.NET version> is the runtime the game is built with, 10.0.14: the shim is .NET's own source of
# that version, from NativeAOT's Linux package (runtime.linux-x64.Microsoft.DotNet.ILCompiler, its
# native/src), built against OpenSSL as NativeAOT's StaticOpenSslLinking builds it on Linux, so its
# entry points are the ones that version's managed code calls. <out> gets, for each processor
# (linux-bionic-arm64, linux-bionic-x64), libssl.a, libcrypto.a and the shim,
# libSystem.Security.Cryptography.Native.OpenSsl.Linked.a — a name of its own, as the player's crate
# finds each library by its name, and the runtime's shim, which it takes the place of, is called
# libSystem.Security.Cryptography.Native.OpenSsl.a — and beside them OpenSSL's license and what was
# built. Runs on Linux, with perl, make, cmake, curl and unzip: in CI, or in tools/android-openssl's
# Docker image (tools/android-openssl.ps1).
set -eu

DOTNET_VERSION=${1:?the .NET version, as 10.0.14}
OUT=${2:?where the libraries go}
NDK=${ANDROID_NDK_HOME:?the Android NDK}

# OpenSSL's long-term support release, checked as it was released.
OPENSSL_VERSION=3.5.9
OPENSSL_SHA256=603f5602e2eef00d77fbd429d34dcd5822bb301757a1bc9cdb24c670f1eb859a

# The oldest Android a game runs on (AbyssAndroidApi).
API=26

WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$OUT"
OUT=$(cd "$OUT" && pwd)

curl -sSfL -o "$WORK/openssl.tar.gz" "https://github.com/openssl/openssl/releases/download/openssl-$OPENSSL_VERSION/openssl-$OPENSSL_VERSION.tar.gz"
echo "$OPENSSL_SHA256  $WORK/openssl.tar.gz" | sha256sum -c -

curl -sSfL -o "$WORK/ilcompiler.nupkg" "https://api.nuget.org/v3-flatcontainer/runtime.linux-x64.microsoft.dotnet.ilcompiler/$DOTNET_VERSION/runtime.linux-x64.microsoft.dotnet.ilcompiler.$DOTNET_VERSION.nupkg"
unzip -q "$WORK/ilcompiler.nupkg" 'native/src/*' -d "$WORK/ilcompiler"
SHIM="$WORK/ilcompiler/native/src/libs/System.Security.Cryptography.Native"

export ANDROID_NDK_ROOT="$NDK"
export PATH="$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin:$PATH"
JOBS=$(nproc)

for each in "linux-bionic-arm64 android-arm64 arm64-v8a" "linux-bionic-x64 android-x86_64 x86_64"; do
    set -- $each
    rid=$1
    target=$2
    abi=$3
    echo "== $rid"

    # OpenSSL as static libraries, position independent, as they go into a shared library.
    source="$WORK/openssl-$rid"
    prefix="$WORK/prefix-$rid"
    mkdir -p "$source"
    tar xzf "$WORK/openssl.tar.gz" -C "$source" --strip-components=1
    (
        cd "$source"
        ./Configure "$target" "-D__ANDROID_API__=$API" -fPIC no-shared no-tests no-docs no-apps no-module \
            --prefix="$prefix" --libdir=lib >/dev/null
        make -j"$JOBS" build_libs >/dev/null
        make install_dev >/dev/null
    )

    # .NET's shim over it, its static library, as NativeAOT's local build makes it.
    shim="$WORK/shim-$rid"
    cmake -S "$SHIM" -B "$shim" \
        -DCMAKE_TOOLCHAIN_FILE="$NDK/build/cmake/android.toolchain.cmake" \
        -DANDROID_ABI="$abi" -DANDROID_PLATFORM="android-$API" -DCMAKE_BUILD_TYPE=Release \
        -DLOCAL_BUILD:STRING=1 \
        -DOPENSSL_ROOT_DIR="$prefix" -DOPENSSL_USE_STATIC_LIBS=TRUE -DCMAKE_FIND_ROOT_PATH="$prefix" >/dev/null
    cmake --build "$shim" --target System.Security.Cryptography.Native.OpenSsl-Static -j "$JOBS" >/dev/null

    mkdir -p "$OUT/$rid"
    cp "$prefix/lib/libssl.a" "$prefix/lib/libcrypto.a" "$OUT/$rid/"
    cp "$shim/libSystem.Security.Cryptography.Native.OpenSsl.a" "$OUT/$rid/libSystem.Security.Cryptography.Native.OpenSsl.Linked.a"
    ls -l "$OUT/$rid"
done

cp "$WORK/openssl-linux-bionic-arm64/LICENSE.txt" "$OUT/LICENSE-OpenSSL.txt"
printf 'OpenSSL %s\n.NET %s (System.Security.Cryptography.Native)\nAndroid API %s\n' "$OPENSSL_VERSION" "$DOTNET_VERSION" "$API" > "$OUT/VERSIONS.txt"
cat "$OUT/VERSIONS.txt"
