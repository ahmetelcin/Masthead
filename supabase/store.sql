-- Masthead plugin store: ratings, comments, reports and download counts.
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

alter table store.plugins enable row level security;
alter table store.profiles enable row level security;
alter table store.reviews enable row level security;
alter table store.reports enable row level security;
alter table store.owners enable row level security;
revoke all on all tables in schema store from public, anon, authenticated;

insert into store.plugins (id) values ('ghelper'), ('sonar'), ('steam'), ('taskbar') on conflict do nothing;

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

-- Counts a first install. It stores nothing about who installed.
create or replace function public.store_count(plugin_id text) returns void
language sql volatile security definer set search_path = '' as $$
  update store.plugins p set downloads = p.downloads + 1 where p.id = plugin_id;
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
  clean text := btrim(coalesce(new_body, ''));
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
  if (select count(*) from store.reports x where x.user_id = me and x.sent > now() - interval '1 day') >= 20 then
    raise exception 'too_many';
  end if;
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

-- Everything the account wrote goes with it.
create or replace function public.store_delete_account() returns void
language plpgsql volatile security definer set search_path = '' as $$
declare
  me uuid := store.need_user();
begin
  delete from auth.users u where u.id = me;
end;
$$;

-- Who can call what ----------------------------------------------------------

revoke execute on all functions in schema store from public, anon, authenticated;
revoke execute on function public.store_plugins(), public.store_reviews(text, integer), public.store_count(text), public.store_me(),
  public.store_set_name(text), public.store_save_review(text, integer, text), public.store_delete_review(uuid),
  public.store_report_review(uuid), public.store_clear_reports(uuid), public.store_delete_account() from public, anon, authenticated;
grant execute on function public.store_plugins(), public.store_reviews(text, integer), public.store_count(text) to anon, authenticated;
grant execute on function public.store_me(), public.store_set_name(text), public.store_save_review(text, integer, text), public.store_delete_review(uuid),
  public.store_report_review(uuid), public.store_clear_reports(uuid), public.store_delete_account() to authenticated;

notify pgrst, 'reload schema';
