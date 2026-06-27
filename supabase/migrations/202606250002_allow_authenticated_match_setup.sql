alter table public.rooms enable row level security;
alter table public.matches enable row level security;
alter table public.match_players enable row level security;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'rooms'
      and policyname = 'rooms_select_authenticated'
  ) then
    create policy rooms_select_authenticated
      on public.rooms
      for select
      to authenticated
      using (true);
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'rooms'
      and policyname = 'rooms_insert_own_host'
  ) then
    create policy rooms_insert_own_host
      on public.rooms
      for insert
      to authenticated
      with check (host_player_id = auth.uid());
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'matches'
      and policyname = 'matches_select_authenticated'
  ) then
    create policy matches_select_authenticated
      on public.matches
      for select
      to authenticated
      using (true);
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'matches'
      and policyname = 'matches_insert_room_host'
  ) then
    create policy matches_insert_room_host
      on public.matches
      for insert
      to authenticated
      with check (
        exists (
          select 1
          from public.rooms
          where rooms.id = matches.room_id
            and rooms.host_player_id = auth.uid()
        )
      );
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'match_players'
      and policyname = 'match_players_select_authenticated'
  ) then
    create policy match_players_select_authenticated
      on public.match_players
      for select
      to authenticated
      using (true);
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'match_players'
      and policyname = 'match_players_insert_self'
  ) then
    create policy match_players_insert_self
      on public.match_players
      for insert
      to authenticated
      with check (player_id = auth.uid());
  end if;
end $$;
