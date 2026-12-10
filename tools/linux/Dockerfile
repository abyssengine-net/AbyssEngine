# The engine's tests on Linux x64, for a computer with none: what the Build workflow's Linux runner
# installs to build the engine, what winit opens a window with, Mesa's software Vulkan (lavapipe)
# for Bevy to draw with no GPU, Xvfb for a screen, GStreamer's base and good plugins, which a video
# the editor records is written with (a Steam Deck has the same), and its libav and bad plugins,
# whose H.264 and AAC decoders a game's video is played with and whose OpenH264 and AAC encoders the
# video tests make their videos with, Pango and a font, which the editor's splash draws its text
# with, and .NET's SDK. Run by tools/test-linux.ps1.
#
# Debian 13: the newest glibc, which the editor's interface library, built here, must still not need
# (dotnet/tests/Abyss.DearImGui.Tests). Run as a user, not root, whom a file's permissions do not
# stop: tests that a folder cannot be written to would write to it.
FROM rust:1-trixie

RUN apt-get update && apt-get install -y --no-install-recommends \
        pkg-config libasound2-dev libudev-dev libx11-dev libxkbcommon-dev \
        libxcursor1 libxrandr2 libxi6 libxkbcommon-x11-0 libx11-xcb1 \
        mesa-vulkan-drivers libvulkan1 xvfb xauth \
        gstreamer1.0-plugins-base gstreamer1.0-plugins-good gstreamer1.0-libav \
        gstreamer1.0-plugins-bad libpangocairo-1.0-0 fonts-dejavu-core \
        cmake clang git git-lfs ca-certificates curl \
    && rm -rf /var/lib/apt/lists/*

# The toolchain rust/rust-toolchain.toml pins, given by test-linux.ps1, so a run does not fetch it.
ARG RUST
RUN rustup toolchain install "$RUST" --profile minimal --component rustfmt,clippy \
    && rustup default "$RUST"

RUN curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet \
    && ln -s /usr/share/dotnet/dotnet /usr/local/bin/dotnet \
    && rm /tmp/dotnet-install.sh

# The user, and the folders the volumes are mounted on, made theirs so a new volume is too.
RUN useradd --create-home --uid 1000 abyss \
    && mkdir -p /work /home/abyss/.cargo/registry /home/abyss/.nuget \
    && chown -R abyss:abyss /work /home/abyss

USER abyss
# Debug builds with line tables alone, which a panic's backtrace needs: on Linux a library keeps
# its debugging information in itself, which made the engine's 1.9 GB, copied into each of the
# sixteen projects' outputs.
ENV CARGO_PROFILE_DEV_DEBUG=line-tables-only \
    CARGO_HOME=/home/abyss/.cargo \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

RUN git config --global --add safe.directory '*'
