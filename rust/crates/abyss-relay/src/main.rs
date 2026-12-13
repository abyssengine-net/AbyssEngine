//! The relay's program: `abyss-relay [--port 7777] [--here-only] [--players 16] [--games 10000]
//! [--service 0.0.0.0:7778] [--behind-proxy]`.
//!
//! Serves on every network on the port, UDP and TCP, or on this computer alone with `--here-only`,
//! which no firewall asks about: what a game is tried on before it ships. It says in its output each
//! game that opens and closes, never who played.
//!
//! Beside the engine's backend, `--service` names where the backend connects to it, to allow each
//! project's games and count what they pass, and `--behind-proxy` takes each WebSocket's machine
//! from what the backend, which answers browsers' TLS, says: neither port may be reached from
//! anywhere else.

use std::net::{Ipv4Addr, SocketAddr};
use std::process::ExitCode;

use abyss_net::relay::{DEFAULT_PORT, Limits};
use abyss_relay::RelayServer;

/// Says the relay's log lines on its standard error, where a container's log reads them.
struct Logger;

impl log::Log for Logger {
    fn enabled(&self, metadata: &log::Metadata<'_>) -> bool {
        metadata.level() <= log::Level::Info
    }

    fn log(&self, record: &log::Record<'_>) {
        if self.enabled(record.metadata()) {
            eprintln!("{} {}", record.level(), record.args());
        }
    }

    fn flush(&self) {}
}

static LOGGER: Logger = Logger;

/// The value after `name` on the command line, as a number; `default` where it has none.
fn number<T: std::str::FromStr>(args: &[String], name: &str, default: T) -> Result<T, String> {
    match args.iter().position(|arg| arg == name) {
        None => Ok(default),
        Some(at) => args
            .get(at + 1)
            .and_then(|value| value.parse().ok())
            .ok_or_else(|| format!("{name} wants a number after it")),
    }
}

fn main() -> ExitCode {
    let _ = log::set_logger(&LOGGER).map(|()| log::set_max_level(log::LevelFilter::Info));
    let args: Vec<String> = std::env::args().skip(1).collect();
    let defaults = Limits::default();
    let settings = (|| {
        let port = number(&args, "--port", DEFAULT_PORT)?;
        let players_per_game = number(&args, "--players", defaults.players_per_game)?;
        let games = number(&args, "--games", defaults.games)?;
        let service = match args.iter().position(|arg| arg == "--service") {
            None => None,
            Some(at) => Some(
                args.get(at + 1)
                    .and_then(|address| address.parse::<SocketAddr>().ok())
                    .ok_or("--service wants an address after it, such as 0.0.0.0:7778")?,
            ),
        };
        Ok::<_, String>((port, service, Limits { players_per_game, games, ..defaults }))
    })();
    let (port, service, limits) = match settings {
        Ok(settings) => settings,
        Err(why) => {
            eprintln!("{why}");
            return ExitCode::FAILURE;
        }
    };
    let here_only = args.iter().any(|arg| arg == "--here-only");
    let machine = if here_only { Ipv4Addr::LOCALHOST } else { Ipv4Addr::UNSPECIFIED };

    let mut random = [0u8; 32];
    if let Err(why) = getrandom::fill(&mut random) {
        log::error!("the platform gave no random bytes: {why}");
        return ExitCode::FAILURE;
    }
    let mut relay = match RelayServer::bind(SocketAddr::from((machine, port)), limits, &random) {
        Ok(relay) => relay,
        Err(why) => {
            log::error!("cannot relay on port {port}: {why}");
            return ExitCode::FAILURE;
        }
    };
    if let Some(address) = service {
        relay = match relay.with_service(address) {
            Ok(relay) => relay,
            Err(why) => {
                log::error!("cannot listen for its service at {address}: {why}");
                return ExitCode::FAILURE;
            }
        };
        log::info!("carrying the games its service at {address} allows");
    }
    if args.iter().any(|arg| arg == "--behind-proxy") {
        relay.behind_proxy();
        log::info!("taking each WebSocket's machine from its X-Forwarded-For");
    }
    let port_of = |at: std::io::Result<SocketAddr>| at.map(|at| at.port()).unwrap_or_default();
    let (udp, websockets) = (port_of(relay.local_addr()), port_of(relay.websocket_addr()));
    log::info!("relaying on UDP port {udp}, and WebSockets on TCP port {websockets}");
    loop {
        if let Err(why) = relay.pump() {
            log::error!("the relay's socket can no longer be read: {why}");
            return ExitCode::FAILURE;
        }
    }
}
