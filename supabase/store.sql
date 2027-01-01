-- Masthead plugin store: ratings, comments, reports and download counts. Also the problem reports sent from the app.
-- Run the whole file in Supabase > SQL Editor. It can be run again; existing data is kept.
--
-- The tables are in their own schema, which the Data API doesn't expose. The app can only call the functions below.

create schema if not exists store;
revoke all on schema store from public, anon, authenticated;

create table if not exists store.plugins (
  id text primary key check (id ~ '^[a-z0-9-]{1,40}$'),
  downloads bigint not null default 0
);

create table if not exists store.profiles (
  user_id uuid primary key references auth.users (id) on delete cascade,
  name text not null check (char_length(name) between 2 and 30)
);
create unique index if not exists profiles_name on store.profiles (lower(name));

-- One rating per account and plugin. The comment is optional.
create table if not exists store.reviews (
  id uuid primary key default gen_random_uuid(),
  plugin text not null references store.plugins (id) on delete cascade,
  user_id uuid not null references store.profiles (user_id) on delete cascade,
  stars smallint not null check (stars between 1 and 5),
  body text not null default '' check (char_length(body) <= 1000),
  written timestamptz not null default now(),
  unique (plugin, user_id)
);
create index if not exists reviews_user on store.reviews (user_id);

create table if not exists store.reports (
  review uuid not null references store.reviews (id) on delete cascade,
  user_id uuid not null references auth.users (id) on delete cascade,
  sent timestamptz not null default now(),
  primary key (review, user_id)
);
create index if not exists reports_user on store.reports (user_id);

-- Accounts that can delete any comment. Rows are added here by hand only.
create table if not exists store.owners (
  user_id uuid primary key references auth.users (id) on delete cascade
);

-- When an account rated, reported or renamed itself, to slow down floods. Older than a day is deleted every hour.
create table if not exists store.actions (
  user_id uuid not null references auth.users (id) on delete cascade,
  what text not null,
  at timestamptz not null default now()
);
create index if not exists actions_user on store.actions (user_id, what, at);
create index if not exists actions_at on store.actions (at);

-- Which downloads were already counted today. The address itself isn't stored, only a hash with a random salt of that day.
-- Both are deleted within an hour after the day ends (UTC).
create table if not exists store.visits (
  day date not null,
  hash bytea not null,
  primary key (day, hash)
);
create table if not exists store.salts (
  day date primary key,
  salt uuid not null default gen_random_uuid()
);

-- What people wrote to the developer from the app. No account is stored with it. Deleted after 180 days.
create table if not exists store.feedback (
  id uuid primary key default gen_random_uuid(),
  body text not null check (char_length(body) between 5 and 2000),
  contact text not null default '' check (char_length(contact) <= 100),
  version text not null default '' check (char_length(version) <= 30),
  windows text not null default '' check (char_length(windows) <= 30),
  sent timestamptz not null default now()
);
create index if not exists feedback_sent on store.feedback (sent);

alter table store.feedback enable row level security;
alter table store.plugins enable row level security;
alter table store.profiles enable row level security;
alter table store.reviews enable row level security;
alter table store.reports enable row level security;
alter table store.owners enable row level security;
alter table store.actions enable row level security;
alter table store.visits enable row level security;
alter table store.salts enable row level security;
revoke all on all tables in schema store from public, anon, authenticated;

insert into store.plugins (id) values ('ghelper'), ('sonar'), ('steam'), ('taskbar'), ('claude-code'), ('cs2'), ('epic'), ('lol'), ('performance') on conflict do nothing;

create or replace function store.is_owner() returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from store.owners o where o.user_id = (select auth.uid()));
$$;

create or replace function store.need_user() returns uuid
language plpgsql stable security definer set search_path = '' as $$
begin
  if auth.uid() is null then
    raise exception 'sign_in';
  end if;
  return auth.uid();
end;
$$;

-- At most this many a day, and a third of that in an hour.
create or replace function store.limit_to(me uuid, action text, a_day integer) returns void
language plpgsql volatile security definer set search_path = '' as $$
begin
  -- Two requests at the same moment would both see room.
  perform pg_advisory_xact_lock(hashtextextended(me::text, 0));
  delete from store.actions x where x.user_id = me and x.at < now() - interval '1 day';
  if (select count(*) >= a_day or count(*) filter (where x.at > now() - interval '1 hour') >= ceil(a_day / 3.0)
      from store.actions x where x.user_id = me and x.what = action) then
    raise exception 'too_many';
  end if;
  insert into store.actions (user_id, what) values (me, action);
end;
$$;

create extension if not exists pg_cron;

-- Runs every hour, so that old records go away even when nobody uses the store.
create or replace function store.clean_up() returns void
language sql volatile security definer set search_path = '' as $$
  delete from store.actions x where x.at < now() - interval '1 day';
  delete from store.visits v where v.day < (now() at time zone 'utc')::date;
  delete from store.salts s where s.day < (now() at time zone 'utc')::date;
  delete from store.feedback f where f.sent < now() - interval '180 days';
  delete from cron.job_run_details d where d.end_time < now() - interval '7 days';
$$;
select cron.schedule('store-clean-up', '5 * * * *', 'select store.clean_up()');

-- New plugins come from the public list on the website, so publishing one needs no work here. Plugins are only added, never removed.
create extension if not exists http with schema extensions;

create or replace function store.add_new_plugins() returns integer
language plpgsql volatile set search_path = '' as $$
declare
  answer extensions.http_response;
  added integer;
begin
  perform extensions.http_set_curlopt('CURLOPT_TIMEOUT_MS', '10000');
  answer := extensions.http_get('https://ahmetelcin.github.io/Masthead/plugins/catalog.json');
  if answer.status <> 200 or length(answer.content) > 1000000 then
    raise exception 'The plugin list could not be read: %', answer.status;
  end if;
  insert into store.plugins (id)
    select distinct x.plugin ->> 'id' from jsonb_array_elements(answer.content::jsonb -> 'plugins') x (plugin)
    where x.plugin ->> 'id' ~ '^[a-z0-9-]{1,40}$'
    limit 500
    on conflict do nothing;
  get diagnostics added = row_count;
  return added;
end;
$$;
revoke execute on function store.add_new_plugins() from public, anon, authenticated;
select cron.schedule('store-new-plugins', '20 * * * *', 'select store.add_new_plugins()');

-- For everyone ---------------------------------------------------------------

create or replace function public.store_plugins()
returns table (id text, downloads bigint, rating numeric, ratings bigint, reports bigint)
language sql stable security definer set search_path = '' as $$
  select p.id, p.downloads, round(avg(r.stars), 2), count(r.id),
    case when store.is_owner() then
      (select count(distinct x.review) from store.reports x join store.reviews y on y.id = x.review where y.plugin = p.id)
    else 0 end
  from store.plugins p
  left join store.reviews r on r.plugin = p.id
  group by p.id;
$$;

-- Newest first, own review and, for the owner, reported ones on top. One more than a page tells that there are more.
create or replace function public.store_reviews(plugin_id text, skip integer default 0)
returns table (id uuid, name text, stars smallint, body text, at timestamptz, mine boolean, owner boolean, reports bigint)
language sql stable security definer set search_path = '' as $$
  select r.id, p.name, r.stars, r.body, r.written,
    coalesce(r.user_id = (select auth.uid()), false),
    exists (select 1 from store.owners o where o.user_id = r.user_id),
    c.reports
  from store.reviews r
  join store.profiles p on p.user_id = r.user_id
  cross join lateral (
    select case when store.is_owner() then (select count(*) from store.reports x where x.review = r.id) else 0 end as reports
  ) c
  where r.plugin = plugin_id
  order by coalesce(r.user_id = (select auth.uid()), false) desc, c.reports desc, r.written desc, r.id
  limit 21 offset least(greatest(skip, 0), 10000);
$$;

-- Counts a first install, once a day for each plugin and network. The address comes from Cloudflare, so the caller can't choose it.
create or replace function public.store_count(plugin_id text) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  today date := (now() at time zone 'utc')::date;
  address inet := nullif(nullif(current_setting('request.headers', true), '')::json ->> 'cf-connecting-ip', '')::inet;
  day_salt uuid;
begin
  if not exists (select 1 from store.plugins p where p.id = plugin_id) then
    return;
  end if;
  delete from store.visits v where v.day < today;
  delete from store.salts s where s.day < today;
  insert into store.salts (day) values (today) on conflict do nothing;
  select s.salt into day_salt from store.salts s where s.day = today;
  -- One home or office usually gets a whole /64 of IPv6 addresses.
  address := network(set_masklen(address, case when family(address) = 6 then 64 else 32 end));
  insert into store.visits (day, hash)
    values (today, sha256(convert_to(concat_ws('|', day_salt, plugin_id, coalesce(address::text, '?')), 'utf8')))
    on conflict do nothing;
  if found then
    update store.plugins p set downloads = p.downloads + 1 where p.id = plugin_id;
  end if;
end;
$$;

-- A problem report for the developer: 5 a day from a network and 200 a day in all. The network is remembered like in store_count.
create or replace function public.store_send_feedback(new_body text, new_contact text, app text, os text) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  today date := (now() at time zone 'utc')::date;
  address inet := nullif(nullif(current_setting('request.headers', true), '')::json ->> 'cf-connecting-ip', '')::inet;
  day_salt uuid;
  clean text := btrim(coalesce(new_body, ''), E' \n\r\t');
begin
  if char_length(clean) not between 5 and 2000 or char_length(new_contact) > 100 then
    raise exception 'text_length';
  end if;
  perform pg_advisory_xact_lock(hashtextextended('feedback', 0));
  if (select count(*) >= 200 from store.feedback f where f.sent > now() - interval '1 day') then
    raise exception 'too_many';
  end if;
  insert into store.salts (day) values (today) on conflict do nothing;
  select s.salt into day_salt from store.salts s where s.day = today;
  address := network(set_masklen(address, case when family(address) = 6 then 64 else 32 end));
  for slot in 1..6 loop
    if slot = 6 then
      raise exception 'too_many';
    end if;
    -- '#' can't be in a plugin ID, so this never meets a counted download.
    insert into store.visits (day, hash)
      values (today, sha256(convert_to(concat_ws('|', day_salt, '#feedback' || slot, coalesce(address::text, '?')), 'utf8')))
      on conflict do nothing;
    exit when found;
  end loop;
  insert into store.feedback (body, contact, version, windows)
    values (clean, btrim(coalesce(new_contact, '')), left(coalesce(app, ''), 30), left(coalesce(os, ''), 30));
end;
$$;

-- For signed-in users --------------------------------------------------------

create or replace function public.store_me()
returns table (name text, suggested text, owner boolean)
language sql stable security definer set search_path = '' as $$
  select p.name,
    left(coalesce(u.raw_user_meta_data ->> 'user_name', u.raw_user_meta_data ->> 'full_name', u.raw_user_meta_data ->> 'name'), 30),
    store.is_owner()
  from auth.users u
  left join store.profiles p on p.user_id = u.id
  where u.id = store.need_user();
$$;

create or replace function public.store_set_name(new_name text) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
  clean text := btrim(regexp_replace(coalesce(new_name, ''), '[[:cntrl:][:space:]]+', ' ', 'g'));
begin
  if char_length(clean) not between 2 and 30 then
    raise exception 'name_length';
  end if;
  perform store.limit_to(me, 'name', 6);
  insert into store.profiles (user_id, name) values (me, clean)
    on conflict (user_id) do update set name = excluded.name;
exception when unique_violation then
  raise exception 'name_taken';
end;
$$;

create or replace function public.store_save_review(plugin_id text, new_stars integer, new_body text) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
  clean text := btrim(coalesce(new_body, ''), E' \n\r\t');
begin
  if not exists (select 1 from store.profiles p where p.user_id = me) then
    raise exception 'name_first';
  end if;
  if char_length(clean) > 1000 then
    raise exception 'text_length';
  end if;
  if new_stars is null or new_stars not between 1 and 5 or not exists (select 1 from store.plugins p where p.id = plugin_id) then
    raise exception 'invalid';
  end if;
  perform store.limit_to(me, 'review', 30);
  insert into store.reviews (plugin, user_id, stars, body) values (plugin_id, me, new_stars, clean)
    on conflict (plugin, user_id) do update set stars = excluded.stars, body = excluded.body, written = now();
end;
$$;

-- Own review, or any review for the owner.
create or replace function public.store_delete_review(review_id uuid) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
begin
  delete from store.reviews r where r.id = review_id and (r.user_id = me or store.is_owner());
end;
$$;

create or replace function public.store_report_review(review_id uuid) returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
begin
  perform store.limit_to(me, 'report', 30);
  insert into store.reports (review, user_id)
    select r.id, me from store.reviews r where r.id = review_id and r.user_id <> me
    on conflict do nothing;
end;
$$;

-- The owner looked at the comment and it can stay.
create or replace function public.store_clear_reports(review_id uuid) returns void
language plpgsql volatile security definer set search_path = '' as $$
begin
  perform store.need_user();
  if store.is_owner() then
    delete from store.reports x where x.review = review_id;
  end if;
end;
$$;

-- Problem reports, newest first. Nobody but the owner gets any rows.
create or replace function public.store_feedback(skip integer default 0)
returns table (id uuid, body text, contact text, version text, windows text, at timestamptz)
language sql stable security definer set search_path = '' as $$
  select f.id, f.body, f.contact, f.version, f.windows, f.sent
  from store.feedback f
  where store.is_owner()
  order by f.sent desc, f.id
  limit 21 offset least(greatest(skip, 0), 10000);
$$;

create or replace function public.store_delete_feedback(feedback_id uuid) returns void
language plpgsql volatile security definer set search_path = '' as $$
begin
  perform store.need_user();
  if store.is_owner() then
    delete from store.feedback f where f.id = feedback_id;
  end if;
end;
$$;

-- Everything the account wrote goes with it, and so do the leftovers of its sign-ins, which Supabase doesn't link to the account.
create or replace function public.store_delete_account() returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
begin
  delete from auth.flow_state f where f.user_id = me;
  delete from auth.audit_log_entries a where a.payload ->> 'actor_id' = me::text;
  delete from auth.users u where u.id = me;
end;
$$;

-- Who can call what ----------------------------------------------------------

revoke execute on all functions in schema store from public, anon, authenticated;
revoke execute on function public.store_plugins(), public.store_reviews(text, integer), public.store_count(text), public.store_me(),
  public.store_set_name(text), public.store_save_review(text, integer, text), public.store_delete_review(uuid),
  public.store_report_review(uuid), public.store_clear_reports(uuid), public.store_delete_account(),
  public.store_send_feedback(text, text, text, text), public.store_feedback(integer), public.store_delete_feedback(uuid) from public, anon, authenticated;
grant execute on function public.store_plugins(), public.store_reviews(text, integer), public.store_count(text), public.store_send_feedback(text, text, text, text) to anon, authenticated;
grant execute on function public.store_me(), public.store_set_name(text), public.store_save_review(text, integer, text), public.store_delete_review(uuid),
  public.store_report_review(uuid), public.store_clear_reports(uuid), public.store_delete_account(),
  public.store_feedback(integer), public.store_delete_feedback(uuid) to authenticated;

notify pgrst, 'reload schema';
