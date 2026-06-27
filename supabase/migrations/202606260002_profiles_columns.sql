alter table public.profiles
add column if not exists display_name text,
add column if not exists updated_at timestamptz default now();
