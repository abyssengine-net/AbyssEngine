# What tools/android-openssl/build.sh builds with, on a computer that is not Linux: Debian, the tools
# OpenSSL's and .NET's builds run, and the Android NDK, checked as Google publishes it.
FROM debian:trixie-slim

RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl unzip perl make cmake \
    && rm -rf /var/lib/apt/lists/*

ARG NDK=r28c
ARG NDK_SHA1=a7b54a5de87fecd125a17d54f73c446199e72a64
RUN curl -sSfL -o /tmp/ndk.zip "https://dl.google.com/android/repository/android-ndk-$NDK-linux.zip" \
    && echo "$NDK_SHA1  /tmp/ndk.zip" | sha1sum -c - \
    && unzip -q /tmp/ndk.zip -d /opt \
    && rm /tmp/ndk.zip
ENV ANDROID_NDK_HOME=/opt/android-ndk-r28c
