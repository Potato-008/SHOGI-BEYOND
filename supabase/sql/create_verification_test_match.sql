-- Run this manually only in the verification Supabase project.
-- It creates one normal match for the two supplied test users.
-- Replace the room insert block if your rooms table has different required columns.

with test_room as (
  insert into public.rooms (
    id,
    code,
    mode,
    status,
    host_player_id,
    created_at,
    updated_at
  )
  values (
    gen_random_uuid(),
    'TEST01',
    'normal',
    'started',
    '08af933a-1104-4e9a-854b-1c97382d5445'::uuid,
    now(),
    now()
  )
  returning id
),
test_match as (
  insert into public.matches (
    id,
    room_id,
    mode,
    status,
    current_turn,
    move_number,
    initial_state,
    authoritative_state,
    winner,
    result_reason,
    created_at,
    updated_at,
    completed_at
  )
  values (
    gen_random_uuid(),
    (select id from test_room),
    'normal',
    'started',
    'sente',
    0,
    null,
    null,
    null,
    null,
    now(),
    now(),
    null
  )
  returning id
)
insert into public.match_players (match_id, player_id, seat, joined_at)
select id, '08af933a-1104-4e9a-854b-1c97382d5445'::uuid, 'sente', now()
from test_match
union all
select id, 'd4192aa4-6796-4bb1-ac56-782090c99774'::uuid, 'gote', now()
from test_match;
