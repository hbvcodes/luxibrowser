create schema if not exists luxi_private;
revoke all on schema luxi_private from public, anon;
grant usage on schema luxi_private to authenticated;
create function luxi_private.devices() returns table(platform text, signed_in timestamptz, last_refresh timestamptz, current_device boolean)
language sql stable security definer set search_path = '' as $$
 select case when user_agent ilike '%Windows%' then 'Windows'
 when user_agent ilike '%iPhone%' then 'iPhone'
 when user_agent ilike '%iPad%' then 'iPad'
 when user_agent ilike '%Macintosh%' then 'macOS'
 when user_agent ilike '%Android%' then 'Android'
 when user_agent ilike '%Linux%' then 'Linux' else 'Browser' end,
 created_at,coalesce(refreshed_at,created_at),id::text=(auth.jwt()->>'session_id')
 from auth.sessions
 where auth.uid() is not null and user_id=auth.uid()
 and (not_after is null or not_after>now())
 and exists(select 1 from auth.sessions mine where mine.user_id=auth.uid() and mine.id::text=(auth.jwt()->>'session_id') and (mine.not_after is null or mine.not_after>now()))
 order by 4 desc,3 desc limit 100
$$;
revoke all on function luxi_private.devices() from public, anon;
grant execute on function luxi_private.devices() to authenticated;
create function public.luxi_devices() returns table(platform text, signed_in timestamptz, last_refresh timestamptz, current_device boolean)
language sql stable security invoker set search_path = '' as $$ select * from luxi_private.devices() $$;
revoke all on function public.luxi_devices() from public,anon;
grant execute on function public.luxi_devices() to authenticated;
