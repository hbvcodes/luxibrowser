-- Shared across API instances. Limit writes even when clients bypass the Luxi UI.
create schema if not exists luxi_private;
revoke all on schema luxi_private from public,anon,authenticated;
create table luxi_private.write_budget (
  account uuid primary key references auth.users(id) on delete cascade,
  started_at timestamptz not null,
  operations integer not null
);
alter table luxi_private.write_budget enable row level security;
revoke all on luxi_private.write_budget from public,anon,authenticated;

-- Only the trigger may update the private counter, never an API caller.
create function luxi_private.check_write_rate() returns trigger
language plpgsql security definer set search_path='' as $$
declare
  actor uuid := auth.uid();
  used integer;
  stamp timestamptz := clock_timestamp();
begin
  if actor is not null then
    if (case when tg_op='DELETE' then old.owner else new.owner end) is distinct from actor then
      raise insufficient_privilege;
    end if;
    insert into luxi_private.write_budget as b(account,started_at,operations)
      values(actor,stamp,1)
      on conflict(account) do update set
        operations=case when b.started_at <= stamp-interval '1 minute' then 1 else b.operations+1 end,
        started_at=case when b.started_at <= stamp-interval '1 minute' then stamp else b.started_at end
      returning operations into used;
    if used>30 then
      raise sqlstate 'PT429' using message='Write rate exceeded. Retry in one minute.';
    end if;
  end if;
  if tg_op='DELETE' then return old; end if;
  return new;
end $$;
revoke all on function luxi_private.check_write_rate() from public,anon,authenticated;
create trigger luxi_write_rate before insert or update or delete on public.luxi_backups
for each row execute function luxi_private.check_write_rate();
