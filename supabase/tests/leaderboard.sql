begin;

set local role anon;

do $$
declare
    name text := 'Check_' || left(replace(gen_random_uuid()::text, '-', ''), 10);
    short_name text := chr(19968 + floor(random() * 20000)::int);
    new_session jsonb;
    first_token text;
    active_token text;
    account_id text;
    run uuid := gen_random_uuid();
    other_run uuid := gen_random_uuid();
    tied_run uuid := gen_random_uuid();
begin
    if has_schema_privilege(current_user, 'buccaneer_private', 'USAGE')
       or has_schema_privilege('authenticated', 'buccaneer_private', 'USAGE') then
        raise exception 'The browser must not have direct access to account data.';
    end if;
    begin
        perform 1 from buccaneer_private.captains;
        raise exception 'The browser could read accounts directly.';
    exception when insufficient_privilege then null;
    end;
    if (public.buccaneer_auth(name, '12345')->>'status')::int is distinct from 400 then
        raise exception 'Invalid passkeys must be rejected.';
    end if;
    if (public.buccaneer_auth(short_name, '0684')->>'status')::int is distinct from 200
       or (public.buccaneer_auth('  ' || name || ' ⚓. #2  ', '0684')->>'username') is distinct from name || ' ⚓. #2'
       or (public.buccaneer_auth('   ', '0684')->>'status')::int is distinct from 400 then
        raise exception 'Expected one-character and punctuated Unicode usernames to work.';
    end if;
    new_session := public.buccaneer_auth(name, '0364', true);
    if (new_session->>'status')::int is distinct from 200 then raise exception 'Registration failed.'; end if;
    first_token := new_session->>'token';
    account_id := new_session->>'captainId';
    if (public.buccaneer_auth(lower(name), '1234')->>'status')::int is distinct from 401 then
        raise exception 'An invalid passkey must not open a session.';
    end if;
    new_session := public.buccaneer_auth(lower(name), '0364');
    active_token := new_session->>'token';
    if active_token is null or active_token = first_token or account_id is null
       or (public.buccaneer_session(active_token)->>'captainId') is distinct from account_id
       or public.buccaneer_session(first_token) is not null then
        raise exception 'Session rotation or stable account identity failed.';
    end if;
    if public.buccaneer_submit_score(first_token, 50, 20, 1000, false, run) <> 401 then
        raise exception 'A superseded session must not submit a score.';
    end if;
    if public.buccaneer_submit_score(active_token, 15, 20, 1000, false, run) <> 204
       or public.buccaneer_submit_score(active_token, 10, 10, 1200, false, other_run) <> 204
       or public.buccaneer_submit_score(active_token, 15, 11, 1200, false, other_run) <> 204 then
        raise exception 'Score submission failed.';
    end if;
    if not exists (select 1 from public.buccaneer_leaderboard() b where b.username = name and b.completion = 15 and b.day = 20) then
        raise exception 'A replay with equal or lower completion must preserve the unfinished score.';
    end if;
    if public.buccaneer_submit_score(active_token, 21, 13, 900, false, other_run) <> 204 then
        raise exception 'Replay submission failed.';
    end if;
    if not exists (select 1 from public.buccaneer_leaderboard() b where b.username = name and
        b.completion = 21 and b.day = 13 and b."netWorth" = 900 and not b.finished) then
        raise exception 'Higher completion must replace an unfinished score across runs.';
    end if;
    if public.buccaneer_submit_score(active_token, 100, 21, 1300, true, run) <> 204
       or public.buccaneer_submit_score(active_token, 100, 20, 8000, true, run) <> 204
       or public.buccaneer_submit_score(active_token, 100, 22, 8000, true, other_run) <> 204
       or public.buccaneer_submit_score(active_token, 100, 21, 1200, true, other_run) <> 204 then
        raise exception 'Victory sync failed.';
    end if;
    if not exists (select 1 from public.buccaneer_leaderboard() b where b.username = name and
        b.completion = 100 and b.day = 21 and b."netWorth" = 1300 and b.finished) then
        raise exception 'The same run, slower victories, and lower-worth ties must preserve the ranked victory.';
    end if;
    if public.buccaneer_submit_score(active_token, 100, 20, 1100, true, other_run) <> 204 then
        raise exception 'Faster victory submission failed.';
    end if;
    if not exists (select 1 from public.buccaneer_leaderboard() b where b.username = name and
           b.day = 20 and b."netWorth" = 1100 and b.finished) then
        raise exception 'A faster victory must win even with less net worth.';
    end if;
    if public.buccaneer_submit_score(active_token, 100, 20, 1200, true, tied_run) <> 204
       or public.buccaneer_submit_score(active_token, 99, 10, 9999, false, gen_random_uuid()) <> 204 then
        raise exception 'Tiebreak or restart submission failed.';
    end if;
    if not exists (select 1 from public.buccaneer_leaderboard() b where b.username = name and
           b.day = 20 and b."netWorth" = 1200 and b.finished) then
        raise exception 'A tied victory with greater net worth must win and survive a restart.';
    end if;
    perform public.buccaneer_logout(active_token);
    if public.buccaneer_session(active_token) is not null or
        public.buccaneer_submit_score(active_token, 100, 21, 1300, true, run) <> 401 then
        raise exception 'Logout did not revoke the token.';
    end if;
    for attempt in 1..5 loop
        if (public.buccaneer_auth(name, '0000')->>'status')::int is distinct from 401 then
            raise exception 'Expected the first five wrong passkeys to fail.';
        end if;
    end loop;
    if (public.buccaneer_auth(name, '0364')->>'status')::int is distinct from 429 then
        raise exception 'The account attempt limit was not applied.';
    end if;
end $$;

rollback;
