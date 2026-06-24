create table if not exists public.match_results (
  id uuid primary key default gen_random_uuid(),
  match_id uuid not null references public.matches(id) on delete cascade,
  mode text not null,
  winner text,
  reason text,
  completed_at timestamptz not null default now(),
  created_at timestamptz not null default now()
);

create index if not exists match_results_match_id_idx
  on public.match_results(match_id);

create index if not exists match_results_completed_at_idx
  on public.match_results(completed_at desc);
