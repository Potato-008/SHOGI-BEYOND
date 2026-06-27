create or replace function public.cleanup_orphan_online_rooms()
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
  update public.rooms
  set status = 'expired',
      updated_at = now()
  where status in ('waiting', 'ready')
    and coalesce(expires_at, created_at + interval '30 minutes') < now();

  update public.matches
  set status = 'expired',
      updated_at = now()
  where status in ('waiting', 'ready')
    and created_at < now() - interval '30 minutes';

  update public.rooms
  set status = 'expired',
      updated_at = now()
  where status in ('waiting', 'ready')
    and not exists (
      select 1
      from public.matches
      where matches.room_id = rooms.id
    )
    and created_at < now() - interval '5 minutes';
end;
$$;

grant execute on function public.cleanup_orphan_online_rooms() to authenticated;
