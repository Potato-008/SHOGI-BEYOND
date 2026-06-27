# Online Implementation Status

## Current Status

- Unity can create anonymous Supabase users.
- Unity saves player names to `profiles`.
- Unity creates `rooms`, `matches`, and `match_players` for every mode button.
- Normal shogi local moves now call `submit-online-move` before applying locally.
- Unity rebuilds the board from the Edge Function response `state`.
- Unity can join a room by room code and inserts the joining user as `gote`.
- Unity can search for a waiting room with Random Match. If none exists, it creates a waiting normal room.
- Normal Shogi now creates a host waiting room first instead of immediately opening the board.
- Unity uses Supabase Realtime for `matches` updates and falls back to polling if WebSocket connection fails.
- Unity now writes full initial `board` and `hands` JSON for newly created matches instead of compact placeholder state.
- The Edge Function accepts normal piece movement for `gacha`, `cost`, and `merge` modes.
- The Edge Function includes initial server-side merge-drop validation.
- Gacha and cost now create online matches after the setup board is decided, so the visible setup and `authoritative_state` match.
- Online Lobby random matching now has mode-specific buttons for normal, merge, gacha, and cost.
- Expired/orphan waiting rooms can be cleaned by `cleanup_orphan_online_rooms()`.
- Friend invite foundation is added with `friend_invites`, plus minimal Unity Invite/Inbox actions using direct user IDs.
- The deployed `submit-online-move` Edge Function accepts the first normal shogi move and updates:
  - `matches.authoritative_state`
  - `matches.current_turn`
  - `matches.move_number`
  - `moves.move_payload`
  - `moves.state_after`

Verified against the Supabase verification environment on 2026-06-26:

```text
ROOM_OK
MATCH_OK
PLAYER_OK
MOVE_OK moveNumber=1 turn=gote
EDGE_DEPLOY_OK project=vtracuvgaxxolbdlroxi function=submit-online-move
EDGE_NORMALIZE_OK moveNumber=1 turn=gote boardRows=9
UNITY_CSHARP_BUILD_OK Assembly-CSharp.dll
REALTIME_MATCHES_SQL_ADDED
HOST_WAITING_ROOM_ADDED build=2026-06-26-04
FULL_INITIAL_STATE_ADDED build=2026-06-26-05
MODE_VALIDATION_OK gacha/cost/merge firstMove
GACHA_COST_SETUP_AUTHORITATIVE_STATE_ALIGNED
RANDOM_MATCH_MODE_BUTTONS_ADDED build=2026-06-26-06
MERGE_DROP_VALIDATION_OK pawn+pawn
ORPHAN_ROOM_CLEANUP_SQL_ADDED
FRIEND_INVITES_MINIMAL_ADDED build=2026-06-26-07
```

## Important Current Limitations

- Server-side authoritative move validation currently supports `normal` only.
- Room-code join is implemented, but needs two-client manual verification.
- Random Match is implemented as a first pass for normal rooms only.
- Cost, gacha, and merge still need mode-specific online waiting/setup flows.
- Friend invites are not wired yet.
- Merge server validation has initial support, but an actual merge move still needs a two-step test that first creates a hand piece.
- Cost random matching joins an existing waiting cost room. If none exists, it opens cost setup instead of creating an empty cost room.
- Friend invite UX is minimal and uses raw Supabase user IDs until a friend list/search UI exists.
- Japanese font asset is still needed before final UI polish.

## Recommended Next Work Before Design

1. Manually verify room-code join with two clients.
2. Apply the latest SQL migrations in Supabase verification/prod.
3. Add a Japanese font asset to Unity.
4. Start design polish.

Design polish should wait until the flow above is stable.
