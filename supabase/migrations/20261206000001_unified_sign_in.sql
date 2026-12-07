begin;

-- The previous three-argument endpoint remains available to older game builds.
create or replace function public.buccaneer_auth(p_username text, p_passkey text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
    captain buccaneer_private.captains%rowtype;
    display_name text;
    account_key text;
    token text;
    now_at timestamptz;
    expires_at timestamptz;
    registration_count integer;
    created boolean := false;
begin
    display_name := normalize(regexp_replace(p_username, '^[[:space:]]+|[[:space:]]+$', '', 'g'));
    if display_name is null or char_length(display_name) not between 1 and 64
       or display_name ~ '[[:cntrl:]]'
       or p_passkey is null or p_passkey collate "C" !~ '^[0-9]{4}$' then
        return jsonb_build_object('status', 400);
    end if;
    account_key := normalize(upper(display_name));

    select * into captain from buccaneer_private.captains where username_key = account_key for update;
    if not found then
        now_at := clock_timestamp();
        insert into buccaneer_private.registration_window as quota values (true, date_trunc('minute', now_at), 1)
        on conflict (singleton) do update
        set attempts = case when quota.window_start = excluded.window_start then quota.attempts + 1 else 1 end,
            window_start = excluded.window_start
        where quota.window_start <> excluded.window_start or quota.attempts < 24
        returning attempts into registration_count;

        -- The quota row serializes registrations. Another request may have created this name while we waited.
        select * into captain from buccaneer_private.captains where username_key = account_key for update;
        if not found then
            if registration_count is null then return jsonb_build_object('status', 429); end if;
            if (select count(*) from buccaneer_private.captains) >= 5000 then
                return jsonb_build_object('status', 503);
            end if;
            insert into buccaneer_private.captains (username_key, username, passkey_hash)
            values (account_key, display_name, extensions.crypt(buccaneer_private.pin_input(p_passkey), extensions.gen_salt('bf', 11)))
            returning * into captain;
            created := true;
        end if;
    end if;

    now_at := clock_timestamp();
    if captain.attempt_window_ends > now_at and captain.failed_attempts >= 5 then
        return jsonb_build_object('status', 429);
    end if;
    if not created and extensions.crypt(buccaneer_private.pin_input(p_passkey), captain.passkey_hash) <> captain.passkey_hash then
        update buccaneer_private.captains
        set failed_attempts = case when attempt_window_ends > now_at then failed_attempts + 1 else 1 end,
            attempt_window_ends = case when attempt_window_ends > now_at then attempt_window_ends else now_at + interval '15 minutes' end
        where username_key = account_key;
        return jsonb_build_object('status', 401);
    end if;

    token := encode(extensions.gen_random_bytes(32), 'hex');
    expires_at := now_at + interval '24 hours';
    update buccaneer_private.captains
    set failed_attempts = 0, attempt_window_ends = null,
        session_hash = extensions.digest(token, 'sha256'), session_ends = expires_at
    where username_key = account_key;
    return jsonb_build_object('status', 200, 'username', captain.username, 'captainId', captain.captain_id,
        'token', token, 'expiresAt', expires_at);
end;
$$;

revoke all on function public.buccaneer_auth(text, text) from public, anon, authenticated;
grant execute on function public.buccaneer_auth(text, text) to anon, authenticated;
notify pgrst, 'reload schema';
commit;
