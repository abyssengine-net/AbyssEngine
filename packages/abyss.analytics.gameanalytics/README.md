# Analytics: GameAnalytics

GameAnalytics for Analytics. A game sends its events to GameAnalytics from every platform the engine
builds for, with no code of its own: the same `Send` calls the editor's Console shows in Play.

Each platform's game key and secret key go in Project Settings > Analytics > GameAnalytics. Levels
started, completed and failed are sent as progression events, a currency earned and spent as
resource events, purchases as business events, and the game's own events as design events, their
`value` field as the event's value and the rest as custom fields.

Events are kept in the player's folder until GameAnalytics has them, so none are lost when the game
quits or has no network.

© Null Software LLC, 2026. MIT OR Apache-2.0.
