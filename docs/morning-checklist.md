# Morning Checklist

## What Changed Overnight

- Unity now parses Supabase REST / Edge Function JSON responses.
- Unity now rebuilds the board from `authoritative_state` when the server accepts a normal move.
- Unity now has room-code join from Online Lobby.
- Joining by code inserts the guest into `match_players` as `gote`.
- Joining patches the room to `ready` and the match to `started`.
- Random Match now looks for `waiting` rooms and creates one when none exists.
- Match state is synced by 2-second polling as an initial stand-in for Realtime.
- `submit-online-move` was redeployed and now normalizes old/minimal `authoritative_state` into a full normal-shogi board.

## Your First Unity Check

1. In Unity, wait until script compilation finishes.
2. Confirm the Mode or Online screen shows this build label:

```text
Unity Supabase build 2026-06-26-03
```

3. Press Play.
4. Enter or save a player name.
5. Open Online Lobby.
6. Press `Anonymous Login`.
7. Press `Create Test Match`.
8. Press `Submit First Move`.
9. Confirm the status says the move was accepted and the database `matches.authoritative_state` has a 9-row board.

## Two-Client Room-Code Check

Unity Editor cannot open the same project twice at the same time. To test host and guest properly, use one of these:

- Host in Unity Editor, guest in a Windows build.
- Host on this PC, guest on another PC.
- Host in the current project, guest in a copied project folder.

Recommended flow:

1. Host client: open Online Lobby and create a normal room.
2. Copy the room code shown on the Online Lobby status.
3. Guest client: open Online Lobby, anonymous login, paste the code, press `Join Code`.
4. In Supabase, confirm `match_players` has two rows:
   - host is `sente`
   - guest is `gote`
5. Host moves first.
6. Guest waits a few seconds; the board should sync by polling.
7. Guest moves next.
8. Host waits a few seconds; the board should sync.

## Expected Rough Edges

- Match sync now uses Supabase Realtime first. If WebSocket connection fails, it falls back to polling.
- Direct mode buttons still start the room immediately instead of showing a host waiting screen.
- Random Match is currently normal-mode first pass.
- Server validation still supports normal shogi only.
- Gacha / cost / merge online records exist, but their server validation is not ready.

## Next Recommended Work

1. Implement actual Supabase Realtime subscription.
2. Add a host waiting screen and make direct room creation use `waiting`.
3. Store a full initial state for every mode instead of the compact placeholder JSON.
4. Add gacha / cost / merge Edge Function validators.
5. Only after the online flow is stable, start design polish.
