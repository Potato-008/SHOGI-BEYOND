do $$
begin
  if exists (
    select 1
    from information_schema.columns
    where table_schema = 'public'
      and table_name = 'matches'
      and column_name = 'authorilative_state'
  ) and not exists (
    select 1
    from information_schema.columns
    where table_schema = 'public'
      and table_name = 'matches'
      and column_name = 'authoritative_state'
  ) then
    alter table public.matches
    rename column authorilative_state to authoritative_state;
  end if;
end $$;

alter table public.matches
alter column initial_state set default '{}'::jsonb;

alter table public.matches
alter column authoritative_state set default '{}'::jsonb;

update public.matches
set initial_state = '{}'::jsonb
where initial_state is null;

update public.matches
set authoritative_state = '{}'::jsonb
where authoritative_state is null;

alter table public.matches
alter column initial_state set not null;

alter table public.matches
alter column authoritative_state set not null;
