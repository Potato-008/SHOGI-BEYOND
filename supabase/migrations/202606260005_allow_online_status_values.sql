alter table public.rooms
drop constraint if exists rooms_status_check;

alter table public.rooms
add constraint rooms_status_check
check (status in ('waiting', 'ready', 'started', 'expired', 'canceled', 'completed'));

alter table public.matches
drop constraint if exists matches_status_check;

alter table public.matches
add constraint matches_status_check
check (status in ('waiting', 'ready', 'started', 'completed', 'expired', 'canceled'));
