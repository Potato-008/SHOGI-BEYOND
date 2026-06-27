do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'rooms'
      and policyname = 'rooms_update_host_or_player'
  ) then
    create policy rooms_update_host_or_player
      on public.rooms
      for update
      to authenticated
      using (
        host_player_id = auth.uid()
        or exists (
          select 1
          from public.matches
          join public.match_players
            on match_players.match_id = matches.id
          where matches.room_id = rooms.id
            and match_players.player_id = auth.uid()
        )
      )
      with check (
        host_player_id = auth.uid()
        or exists (
          select 1
          from public.matches
          join public.match_players
            on match_players.match_id = matches.id
          where matches.room_id = rooms.id
            and match_players.player_id = auth.uid()
        )
      );
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'matches'
      and policyname = 'matches_update_host_or_player'
  ) then
    create policy matches_update_host_or_player
      on public.matches
      for update
      to authenticated
      using (
        exists (
          select 1
          from public.rooms
          where rooms.id = matches.room_id
            and rooms.host_player_id = auth.uid()
        )
        or exists (
          select 1
          from public.match_players
          where match_players.match_id = matches.id
            and match_players.player_id = auth.uid()
        )
      )
      with check (
        exists (
          select 1
          from public.rooms
          where rooms.id = matches.room_id
            and rooms.host_player_id = auth.uid()
        )
        or exists (
          select 1
          from public.match_players
          where match_players.match_id = matches.id
            and match_players.player_id = auth.uid()
        )
      );
  end if;
end $$;
