create table public.luxi_backups (
  owner uuid primary key default auth.uid() references auth.users(id) on delete cascade,
  revision uuid not null default gen_random_uuid(),
  payload text not null check (octet_length(payload) between 64 and 4194304),
  saved_at timestamptz not null default now()
);
alter table public.luxi_backups enable row level security;
revoke all on public.luxi_backups from public, anon, authenticated;
grant select,insert,update,delete on public.luxi_backups to authenticated;
create policy own_backup on public.luxi_backups for all to authenticated
  using ((select auth.uid()) = owner) with check ((select auth.uid()) = owner);

-- A bounded signup budget protects the free project. No usernames or IP addresses stored here.
create table public.luxi_signup_budget (
  slot boolean primary key default true check(slot),
  started_at timestamptz not null default now(),
  attempts int not null default 0
);
alter table public.luxi_signup_budget enable row level security;
revoke all on public.luxi_signup_budget from public,anon,authenticated;
grant select,insert,update on public.luxi_signup_budget to service_role;
create policy internal_budget on public.luxi_signup_budget for all to service_role using (true) with check (true);
create function public.luxi_signup_slot() returns boolean language plpgsql security invoker set search_path='' as $$
declare used int;
begin
  insert into public.luxi_signup_budget as b(slot,attempts) values(true,1)
  on conflict(slot) do update set
    attempts=case when b.started_at < now()-interval '10 minutes' then 1 else b.attempts+1 end,
    started_at=case when b.started_at < now()-interval '10 minutes' then now() else b.started_at end
  returning attempts into used;
  return used <= 30;
end $$;
revoke all on function public.luxi_signup_slot() from public,anon,authenticated;
grant execute on function public.luxi_signup_slot() to service_role;
