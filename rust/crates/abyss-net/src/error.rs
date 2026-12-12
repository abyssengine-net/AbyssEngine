use std::fmt;

use crate::packet::SerializationError;

/// Possible reasons for a disconnection.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum DisconnectReason {
    /// Connection was terminated by the transport layer
    Transport,
    /// Connection was terminated by the client
    DisconnectedByClient,
    /// Connection was terminated by the server
    DisconnectedByServer,
    /// Failed to serialize packet
    PacketSerialization(SerializationError),
    /// Failed to deserialize packet
    PacketDeserialization(SerializationError),
    /// Received message from channel with invalid id
    ReceivedInvalidChannelId(u8),
    /// Error occurred in a send channel
    SendChannelError { channel_id: u8, error: ChannelError },
    /// Error occurred in a receive channel
    ReceiveChannelError { channel_id: u8, error: ChannelError },
    /// Nothing came from the other side for longer than its timeout: a player gone without a word,
    /// or a server that never answered.
    TimedOut,
    /// The server had no room for another player.
    ServerFull,
    /// The server plays another game, or another version of this one: its protocol is not ours.
    OtherProtocol,
    /// The server takes only players with a connect token, and this one had none, or one that
    /// expired, was spent, or was made with another key; or it takes no tokens, and this one gave one.
    TokenRefused,
    /// The system would not send to the other side: no way to it, or, on iOS, the player has not let
    /// the game reach the local network.
    Unreachable,
    /// The relay has no game of the code joined by: there never was one, or it ended
    /// ([`crate::relay`]).
    NoSuchGame,
    /// The relay takes no more for now: too many games, or too many asks from this machine.
    RelayBusy,
}

/// Possible errors that can occur in a channel.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ChannelError {
    /// Reliable channel reached maximum allowed memory
    ReliableChannelMaxMemoryReached,
    /// Received an invalid slice message in the channel.
    InvalidSliceMessage,
}

impl fmt::Display for ChannelError {
    fn fmt(&self, fmt: &mut fmt::Formatter) -> fmt::Result {
        use ChannelError::*;

        match *self {
            ReliableChannelMaxMemoryReached => {
                write!(fmt, "reliable channel memory usage was exhausted")
            }
            InvalidSliceMessage => write!(fmt, "received an invalid slice packet"),
        }
    }
}

impl fmt::Display for DisconnectReason {
    fn fmt(&self, fmt: &mut fmt::Formatter) -> fmt::Result {
        use DisconnectReason::*;

        match *self {
            Transport => write!(fmt, "connection terminated by the transport layer"),
            DisconnectedByClient => write!(fmt, "connection terminated by the client"),
            DisconnectedByServer => write!(fmt, "connection terminated by the server"),
            PacketSerialization(err) => write!(fmt, "failed to serialize packet: {err}"),
            PacketDeserialization(err) => write!(fmt, "failed to deserialize packet: {err}"),
            ReceivedInvalidChannelId(id) => {
                write!(fmt, "received message with invalid channel {id}")
            }
            SendChannelError { channel_id, error } => {
                write!(fmt, "send channel {channel_id} with error: {error}")
            }
            TimedOut => write!(fmt, "nothing came from the other side for too long"),
            ServerFull => write!(fmt, "the server is full"),
            OtherProtocol => write!(fmt, "the server plays another version of the game"),
            TokenRefused => write!(
                fmt,
                "the server refused the connect token: none, expired, spent or made with another key"
            ),
            Unreachable => write!(fmt, "the system would not send to the other side"),
            NoSuchGame => write!(fmt, "the relay has no game of that code"),
            RelayBusy => write!(fmt, "the relay takes no more for now"),
            ReceiveChannelError { channel_id, error } => {
                write!(fmt, "receive channel {channel_id} with error: {error}")
            }
        }
    }
}

impl std::error::Error for ChannelError {}
