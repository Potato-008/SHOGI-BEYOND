create table if not exists public.friend_invites (
  id uuid primary key default gen_random_uuid(),
  room_id uuid not null references public.rooms(id) on delete cascade,
  match_id uuid references public.matches(id) on delete cascade,
  from_player_id uuid not null,
  to_player_id uuid not null,
  status text not null default 'pending',
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  expires_at timestamptz not null default now() + interval '30 minutes',
  constraint friend_invites_status_check check (status in ('pending', 'accepted', 'declined', 'expired', 'canceled'))
);

alter table public.friend_invites enable row level security;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'friend_invites'
      and policyname = 'friend_invites_select_involved'
  ) then
    create policy friend_invites_select_involved
      on public.friend_invites
      for select
      to authenticated
      using (from_player_id = auth.uid() or to_player_id = auth.uid());
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'friend_invites'
      and policyname = 'friend_invites_insert_self'
  ) then
    create policy friend_invites_insert_self
      on public.friend_invites
      for insert
      to authenticated
      with check (from_player_id = auth.uid());
  end if;
end $$;

do $$
begin
  if not exists (
    select 1 from pg_policies
    where schemaname = 'public'
      and tablename = 'friend_invites'
      and policyname = 'friend_invites_update_involved'
  ) then
    create policy friend_invites_update_involved
      on public.friend_invites
      for update
      to authenticated
      using (from_player_id = auth.uid() or to_player_id = auth.uid())
      with check (from_player_id = auth.uid() or to_player_id = auth.uid());
  end if;
end $$;
