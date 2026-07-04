alter table public.rooms
add column if not exists match_type text not null default 'private';

alter table public.rooms
drop constraint if exists rooms_match_type_check;

alter table public.rooms
add constraint rooms_match_type_check
check (match_type in ('private', 'random'));

create index if not exists rooms_random_match_waiting_idx
on public.rooms (mode, status, match_type, created_at)
where status = 'waiting' and match_type = 'random';
