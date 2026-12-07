begin;

create schema if not exists extensions;
create extension if not exists pgcrypto with schema extensions;
create schema if not exists buccaneer_private;
revoke all on schema buccaneer_private from public, anon, authenticated;

create table if not exists buccaneer_private.secrets (
    singleton boolean primary key check (singleton),
    pin_pepper bytea not null
);
insert into buccaneer_private.secrets values (true, extensions.gen_random_bytes(32))
on conflict do nothing;

create table if not exists buccaneer_private.registration_window (
    singleton boolean primary key check (singleton),
    window_start timestamptz not null,
    attempts int not null
);

create table if not exists buccaneer_private.captains (
    username_key text primary key,
    username text not null,
    passkey_hash text not null,
    failed_attempts int not null default 0,
    attempt_window_ends timestamptz,
    session_hash bytea unique,
    session_ends timestamptz,
    run_id uuid,
    completion int,
    day int,
    net_worth bigint,
    finished boolean not null default false
);
alter table buccaneer_private.captains add column if not exists captain_id uuid not null default gen_random_uuid();
create unique index if not exists captains_id_idx on buccaneer_private.captains (captain_id);

alter table buccaneer_private.secrets enable row level security;
alter table buccaneer_private.registration_window enable row level security;
alter table buccaneer_private.captains enable row level security;
revoke all on all tables in schema buccaneer_private from public, anon, authenticated;

create or replace function buccaneer_private.pin_input(p_passkey text)
returns text language sql stable set search_path = '' as $$
    select pg_catalog.encode(extensions.hmac(
        pg_catalog.convert_to(p_passkey, 'UTF8'), pin_pepper, 'sha256'), 'hex')
    from buccaneer_private.secrets where singleton
$$;
revoke all on function buccaneer_private.pin_input(text) from public, anon, authenticated;

-- Return status in the JSON envelope so failed-attempt counters commit with the response.
create or replace function public.buccaneer_auth(p_username text, p_passkey text, p_create boolean)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
    captain buccaneer_private.captains%rowtype;
    account_key text;
    token text;
    now_at timestamptz := clock_timestamp();
    expires_at timestamptz;
    registration_count integer;
begin
    if p_username is null or p_username collate "C" !~ '^[A-Za-z0-9_-]{3,20}$'
       or p_passkey is null or p_passkey collate "C" !~ '^[0-9]{4}$'
       or p_create is null then
        return jsonb_build_object('status', 400);
    end if;
    account_key := upper(p_username collate "C");
    token := encode(extensions.gen_random_bytes(32), 'hex');
    expires_at := now_at + interval '24 hours';

    if p_create then
        insert into buccaneer_private.registration_window as quota values (true, date_trunc('minute', now_at), 1)
        on conflict (singleton) do update
        set attempts = case when quota.window_start = excluded.window_start then quota.attempts + 1 else 1 end,
            window_start = excluded.window_start
        where quota.window_start <> excluded.window_start or quota.attempts < 24
        returning attempts into registration_count;
        if registration_count is null then return jsonb_build_object('status', 429); end if;
        if exists (select 1 from buccaneer_private.captains c where c.username_key = account_key) then
            return jsonb_build_object('status', 409);
        end if;
        if (select count(*) from buccaneer_private.captains) >= 5000 then
            return jsonb_build_object('status', 503);
        end if;

        insert into buccaneer_private.captains (username_key, username, passkey_hash, session_hash, session_ends)
        values (account_key, p_username, extensions.crypt(buccaneer_private.pin_input(p_passkey), extensions.gen_salt('bf', 11)),
            extensions.digest(token, 'sha256'), expires_at)
        returning * into captain;
    else
        select * into captain from buccaneer_private.captains where username_key = account_key for update;
        if not found then return jsonb_build_object('status', 401); end if;
        now_at := clock_timestamp();
        if captain.attempt_window_ends > now_at and captain.failed_attempts >= 5 then
            return jsonb_build_object('status', 429);
        end if;
        if extensions.crypt(buccaneer_private.pin_input(p_passkey), captain.passkey_hash) <> captain.passkey_hash then
            update buccaneer_private.captains
            set failed_attempts = case when attempt_window_ends > now_at then failed_attempts + 1 else 1 end,
                attempt_window_ends = case when attempt_window_ends > now_at then attempt_window_ends else now_at + interval '15 minutes' end
            where username_key = account_key;
            return jsonb_build_object('status', 401);
        end if;

        update buccaneer_private.captains
        set failed_attempts = 0, attempt_window_ends = null,
            session_hash = extensions.digest(token, 'sha256'), session_ends = expires_at
        where username_key = account_key;
    end if;
    return jsonb_build_object('status', 200, 'username', captain.username, 'captainId', captain.captain_id,
        'token', token, 'expiresAt', expires_at);
end;
$$;

create or replace function public.buccaneer_session(p_token text)
returns jsonb language sql stable security definer set search_path = '' as $$
    select jsonb_build_object('username', c.username, 'captainId', c.captain_id)
    from buccaneer_private.captains c
    where p_token collate "C" ~ '^[a-f0-9]{64}$'
      and c.session_hash = extensions.digest(p_token, 'sha256') and c.session_ends > statement_timestamp()
$$;

create or replace function public.buccaneer_logout(p_token text)
returns integer language plpgsql security definer set search_path = '' as $$
begin
    if p_token collate "C" ~ '^[a-f0-9]{64}$' then
        update buccaneer_private.captains set session_hash = null, session_ends = null
        where session_hash = extensions.digest(p_token, 'sha256');
    end if;
    return 204;
end;
$$;

create or replace function public.buccaneer_submit_score(
    p_token text, p_completion int, p_day int, p_net_worth bigint, p_finished boolean, p_run_id uuid)
returns integer language plpgsql security definer set search_path = '' as $$
declare
    captain buccaneer_private.captains%rowtype;
begin
    if p_token is null or p_token collate "C" !~ '^[a-f0-9]{64}$' then return 401; end if;
    if p_completion is null or p_completion not between 0 and 100 or p_day is null or p_day not between 1 and 1000000
       or p_net_worth is null or p_net_worth not between 0 and 10000000000
       or p_run_id is null or p_run_id = '00000000-0000-0000-0000-000000000000'::uuid
       or p_finished is distinct from (p_completion = 100) then
        return 400;
    end if;
    select * into captain from buccaneer_private.captains
    where session_hash = extensions.digest(p_token, 'sha256') and session_ends > clock_timestamp()
    for update;
    if not found then return 401; end if;
    if not captain.finished and (captain.run_id is null or
        (p_run_id = captain.run_id and p_day >= captain.day) or
        (p_run_id <> captain.run_id and p_completion > captain.completion)) then
        update buccaneer_private.captains
        set run_id = p_run_id, completion = p_completion, day = p_day, net_worth = p_net_worth, finished = p_finished
        where username_key = captain.username_key and
            (run_id, completion, day, net_worth, finished) is distinct from
            (p_run_id, p_completion, p_day, p_net_worth, p_finished);
    end if;
    return 204;
end;
$$;

create or replace function public.buccaneer_leaderboard()
returns table (username text, completion int, day int, "netWorth" bigint, finished boolean)
language sql stable security definer set search_path = '' as $$
    select c.username, c.completion, c.day, c.net_worth, c.finished
    from buccaneer_private.captains c where c.run_id is not null
    order by c.completion desc, c.day asc, c.net_worth desc, c.username_key asc
    limit 100
$$;

revoke all on function public.buccaneer_auth(text, text, boolean) from public, anon, authenticated;
revoke all on function public.buccaneer_session(text) from public, anon, authenticated;
revoke all on function public.buccaneer_logout(text) from public, anon, authenticated;
revoke all on function public.buccaneer_submit_score(text, int, int, bigint, boolean, uuid) from public, anon, authenticated;
revoke all on function public.buccaneer_leaderboard() from public, anon, authenticated;
grant execute on function public.buccaneer_auth(text, text, boolean) to anon, authenticated;
grant execute on function public.buccaneer_session(text) to anon, authenticated;
grant execute on function public.buccaneer_logout(text) to anon, authenticated;
grant execute on function public.buccaneer_submit_score(text, int, int, bigint, boolean, uuid) to anon, authenticated;
grant execute on function public.buccaneer_leaderboard() to anon, authenticated;

notify pgrst, 'reload schema';
commit;
