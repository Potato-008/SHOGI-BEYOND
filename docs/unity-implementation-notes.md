# Shogi Beyond Unity Implementation Notes

## Implemented in Unity

- Runtime-generated uGUI app bootstrap. The app starts from any scene via `ShogiBeyondApp`.
- Title, player name, mode select, gacha preview, cost setup, online lobby mock, guard, and match screens.
- Local persistence with `PlayerPrefs` for player name, cost favorite, and local stats.
- 9x9 shogi board, hands, turns, move highlights, last move highlight, resignation, and result display.
- Normal shogi initial setup.
- Gacha shogi weighted setup with fixed kings and nifu prevention.
- Cost shogi setup within the own three ranks, fixed king, default piece costs, cost limit, and a single favorite slot.
- Merge shogi base behavior: dropping a captured piece onto an own piece creates a merged piece for supported recipes.
- Core rule validation for movement, captures, demotion into hand, promotion, forced promotion, nifu, illegal self-check, checkmate, repetition draw, and pawn-drop mate prevention.

## Current compromises

- Online lobby, room, friend, and invitation flows are local UI mocks. No external backend is called yet.
- Supabase is not wired into Unity. A Unity-friendly backend option must be selected before implementing authoritative online moves.
- CPU Battle remains menu-only, matching the existing specification.
- Ads and ad-free entitlement are placeholders only.
- Merge piece names and recipe-specific presentation are simplified to a single `M` board label. Movement combines material movement, with representative extra forward-two behavior for the specified pawn recipes.
- Promotion choice currently auto-promotes when promotion is available. A modal choice should be added before release.
- Cost favorites are implemented as one slot in this first Unity pass. The specification allows up to five.

## User preparation needed

- Decide backend path:
  - Keep Supabase via REST + Realtime WebSocket in Unity, plus Edge Function calls.
  - Or switch to Unity Gaming Services / another authoritative backend.
- Provide final production Supabase URL/key or equivalent backend credentials outside committed files.
- Provide an authoritative move-validation endpoint for online play. The client should continue sending move candidates only.
- Choose ad SDK and purchase entitlement service if ads/ad-free purchase should ship.
- Provide production Japanese-capable fonts for UI text. The current first pass uses built-in runtime fonts and ASCII piece labels for compatibility.
