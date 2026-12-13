# The engine's relay, as the backend's deploy runs it beside its API. Built with the workspace as the
# context, as cargo reads every member's manifest even to build one:
#
#   docker build -f rust/crates/abyss-relay/Dockerfile -t abyss-relay rust
#
# Ports: 7777 UDP for games, 7777 TCP for WebSockets, which reach it through the backend's /relay, and
# the service port --service names, which only the backend may reach.

# The version rust-toolchain.toml pins, so rustup has nothing to fetch but its components.
FROM rust:1.100.0-slim-trixie AS build
WORKDIR /src
COPY . .
RUN cargo build --release --locked -p abyss-relay

FROM debian:trixie-slim
COPY --from=build /src/target/release/abyss-relay /usr/local/bin/abyss-relay
# Nobody: it needs no file and no port below 1024.
USER 65534:65534
EXPOSE 7777/udp 7777/tcp
ENTRYPOINT ["abyss-relay"]
