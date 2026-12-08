begin;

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

    if captain.run_id is null
        or (not captain.finished and (
            (p_run_id = captain.run_id and p_day >= captain.day)
            or (p_run_id <> captain.run_id and p_completion > captain.completion)))
        or (captain.finished and p_run_id <> captain.run_id and p_finished and (
            p_day < captain.day or (p_day = captain.day and p_net_worth > captain.net_worth))) then
        update buccaneer_private.captains
        set run_id = p_run_id, completion = p_completion, day = p_day, net_worth = p_net_worth, finished = p_finished
        where username_key = captain.username_key and
            (run_id, completion, day, net_worth, finished) is distinct from
            (p_run_id, p_completion, p_day, p_net_worth, p_finished);
    end if;
    return 204;
end;
$$;

commit;
