alter table public.rooms
drop constraint if exists rooms_mode_check;

alter table public.rooms
add constraint rooms_mode_check
check (mode in ('normal', 'gacha', 'cost', 'merge'));

alter table public.matches
drop constraint if exists matches_mode_check;

alter table public.matches
add constraint matches_mode_check
check (mode in ('normal', 'gacha', 'cost', 'merge'));
