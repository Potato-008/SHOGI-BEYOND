# Supabase Edge Function Setup

## Function

Path:

```text
supabase/functions/submit-online-move/index.ts
```

This first version validates only normal shogi moves.

## Expected Tables

The function currently expects these columns:

### `matches`

- `id`
- `mode`
- `status`
- `current_turn`
- `move_number`
- `initial_state`
- `authoritative_state`
- `winner`
- `result_reason`
- `created_at`
- `updated_at`
- `completed_at`

`authoritative_state` is the authoritative JSON state:

- `mode`
- `board`
- `hands`
- `turn`
- `moveNumber`
- `status`
- `winner`
- `resultReason`
- `lastMove`
- `positionHistory`

### `match_players`

- `match_id`
- `player_id`
- `seat`
- `joined_at`

`seat` must be `sente` or `gote`.

### `moves`

- `match_id`
- `move_number`
- `player_id`
- `seat`
- `move_payload`
- `state_after`
- `created_at`

The function deletes existing rows for the match and inserts the latest accepted move payload.

### `match_results`

- `match_id`
- `mode`
- `winner`
- `reason`
- `completed_at`

Migration / setup SQL:

```text
supabase/migrations/202606250001_add_match_results.sql
supabase/migrations/202606250002_allow_authenticated_match_setup.sql
supabase/migrations/202606260001_allow_authenticated_profiles.sql
supabase/migrations/202606260002_profiles_columns.sql
supabase/migrations/202606260003_allow_normal_online_mode.sql
supabase/migrations/202606260004_fix_authoritative_state_column.sql
supabase/migrations/202606260005_allow_online_status_values.sql
```

Verification-only test match SQL:

```text
supabase/sql/create_verification_test_match.sql
```

## Secrets

Do not put `service_role` in Unity.

The Edge Function uses Supabase-provided environment variables:

```text
SUPABASE_URL
SUPABASE_ANON_KEY
SUPABASE_SERVICE_ROLE_KEY
```

## Deploy

From the repository root:

```powershell
npx.cmd supabase login
npx.cmd supabase init
npx.cmd supabase link --project-ref vtracuvgaxxolbdlroxi
npx.cmd supabase functions deploy submit-online-move
```

If `supabase init` says the project is already initialized, skip it.
