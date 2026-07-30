create extension if not exists pgcrypto with schema extensions;

create type public.household_role as enum ('owner', 'admin', 'member');
create type public.stock_unit as enum ('piece', 'kg', 'g', 'l', 'ml');
create type public.barcode_format as enum ('EAN-13', 'EAN-8', 'UPC-A', 'UPC-E', 'Code 128', 'Unknown');

create table public.households (
  id uuid primary key default gen_random_uuid(),
  name text not null check (length(btrim(name)) between 1 and 100),
  created_by uuid not null references auth.users(id) on delete restrict,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create table public.household_members (
  household_id uuid not null references public.households(id) on delete cascade,
  user_id uuid not null references auth.users(id) on delete cascade,
  role public.household_role not null default 'member',
  created_at timestamptz not null default now(),
  primary key (household_id, user_id)
);
create index household_members_user_id_idx on public.household_members (user_id, household_id);

create table public.storage_locations (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  name text not null check (length(btrim(name)) between 1 and 100),
  icon text,
  sort_order integer not null default 0,
  is_active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (household_id, id)
);
create unique index storage_locations_household_name_ci_uidx on public.storage_locations (household_id, lower(btrim(name)));
create index storage_locations_household_sort_idx on public.storage_locations (household_id, is_active, sort_order, name);

create table public.categories (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  name text not null check (length(btrim(name)) between 1 and 100),
  icon text,
  sort_order integer not null default 0,
  is_active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (household_id, id)
);
create unique index categories_household_name_ci_uidx on public.categories (household_id, lower(btrim(name)));
create index categories_household_sort_idx on public.categories (household_id, is_active, sort_order, name);

create table public.products (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  name text not null check (length(btrim(name)) between 1 and 200),
  category_id uuid,
  stock_unit public.stock_unit not null,
  minimum_quantity numeric(12,3) not null default 0 check (minimum_quantity >= 0),
  default_location_id uuid,
  thumbnail_path text,
  is_active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  created_by uuid not null references auth.users(id) on delete restrict,
  updated_by uuid not null references auth.users(id) on delete restrict,
  unique (household_id, id),
  foreign key (household_id, category_id) references public.categories(household_id, id) on delete restrict,
  foreign key (household_id, default_location_id) references public.storage_locations(household_id, id) on delete restrict
);
create index products_household_active_name_idx on public.products (household_id, is_active, name);
create index products_household_category_idx on public.products (household_id, category_id) where is_active;
create index products_name_search_idx on public.products using gin (to_tsvector('simple', name));

create table public.product_barcodes (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  product_id uuid not null,
  code text not null check (length(btrim(code)) between 1 and 128),
  format public.barcode_format not null default 'Unknown',
  label text,
  brand text,
  package_quantity numeric(12,3) not null default 1 check (package_quantity > 0),
  is_active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (household_id, id),
  foreign key (household_id, product_id) references public.products(household_id, id) on delete cascade
);
create unique index product_barcodes_active_code_uidx on public.product_barcodes (household_id, code) where is_active;
create index product_barcodes_household_product_idx on public.product_barcodes (household_id, product_id) where is_active;
create index product_barcodes_code_idx on public.product_barcodes (code);

create table public.inventory_balances (
  household_id uuid not null references public.households(id) on delete cascade,
  product_id uuid not null,
  storage_location_id uuid not null,
  quantity numeric(12,3) not null default 0 check (quantity >= 0),
  updated_at timestamptz not null default now(),
  primary key (household_id, product_id, storage_location_id),
  foreign key (household_id, product_id) references public.products(household_id, id) on delete restrict,
  foreign key (household_id, storage_location_id) references public.storage_locations(household_id, id) on delete restrict
);
create index inventory_balances_location_idx on public.inventory_balances (household_id, storage_location_id, product_id);

create table public.inventory_transactions (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  product_id uuid not null,
  storage_location_id uuid not null,
  barcode_id uuid,
  delta numeric(12,3) not null check (delta <> 0),
  resulting_quantity numeric(12,3) not null check (resulting_quantity >= 0),
  reason text not null check (length(btrim(reason)) between 1 and 100),
  client_operation_id uuid not null,
  created_by uuid not null references auth.users(id) on delete restrict,
  created_at timestamptz not null default now(),
  foreign key (household_id, product_id) references public.products(household_id, id) on delete restrict,
  foreign key (household_id, storage_location_id) references public.storage_locations(household_id, id) on delete restrict,
  foreign key (household_id, barcode_id) references public.product_barcodes(household_id, id) on delete restrict,
  unique (created_by, client_operation_id)
);
create index inventory_transactions_product_created_idx on public.inventory_transactions (household_id, product_id, created_at desc);
create index inventory_transactions_location_created_idx on public.inventory_transactions (household_id, storage_location_id, created_at desc);

create function public.set_updated_at()
returns trigger
language plpgsql
set search_path = ''
as $$
begin
  new.updated_at := now();
  return new;
end;
$$;

create trigger households_set_updated_at before update on public.households for each row execute function public.set_updated_at();
create trigger storage_locations_set_updated_at before update on public.storage_locations for each row execute function public.set_updated_at();
create trigger categories_set_updated_at before update on public.categories for each row execute function public.set_updated_at();
create trigger products_set_updated_at before update on public.products for each row execute function public.set_updated_at();
create trigger product_barcodes_set_updated_at before update on public.product_barcodes for each row execute function public.set_updated_at();
create trigger inventory_balances_set_updated_at before update on public.inventory_balances for each row execute function public.set_updated_at();

create function public.is_household_member(p_household_id uuid, p_user_id uuid default auth.uid())
returns boolean
language sql
stable
security definer
set search_path = ''
as $$
  select exists (
    select 1 from public.household_members hm
    where hm.household_id = p_household_id and hm.user_id = p_user_id
  );
$$;

create function public.has_household_role(p_household_id uuid, p_roles public.household_role[], p_user_id uuid default auth.uid())
returns boolean
language sql
stable
security definer
set search_path = ''
as $$
  select exists (
    select 1 from public.household_members hm
    where hm.household_id = p_household_id and hm.user_id = p_user_id and hm.role = any(p_roles)
  );
$$;

revoke all on function public.is_household_member(uuid, uuid) from public, anon;
revoke all on function public.has_household_role(uuid, public.household_role[], uuid) from public, anon;
grant execute on function public.is_household_member(uuid, uuid) to authenticated;
grant execute on function public.has_household_role(uuid, public.household_role[], uuid) to authenticated;

alter table public.households enable row level security;
alter table public.household_members enable row level security;
alter table public.storage_locations enable row level security;
alter table public.categories enable row level security;
alter table public.products enable row level security;
alter table public.product_barcodes enable row level security;
alter table public.inventory_balances enable row level security;
alter table public.inventory_transactions enable row level security;

create policy households_select_member on public.households for select to authenticated using (public.is_household_member(id));
create policy households_update_admin on public.households for update to authenticated using (public.has_household_role(id, array['owner','admin']::public.household_role[])) with check (public.has_household_role(id, array['owner','admin']::public.household_role[]));
create policy households_delete_owner on public.households for delete to authenticated using (public.has_household_role(id, array['owner']::public.household_role[]));

create policy household_members_select_member on public.household_members for select to authenticated using (public.is_household_member(household_id));
create policy household_members_insert_admin on public.household_members for insert to authenticated with check (public.has_household_role(household_id, array['owner','admin']::public.household_role[]));
create policy household_members_update_owner on public.household_members for update to authenticated using (public.has_household_role(household_id, array['owner']::public.household_role[])) with check (public.has_household_role(household_id, array['owner']::public.household_role[]));
create policy household_members_delete_owner on public.household_members for delete to authenticated using (public.has_household_role(household_id, array['owner']::public.household_role[]));

create policy locations_select_member on public.storage_locations for select to authenticated using (public.is_household_member(household_id));
create policy locations_manage_admin on public.storage_locations for all to authenticated using (public.has_household_role(household_id, array['owner','admin']::public.household_role[])) with check (public.has_household_role(household_id, array['owner','admin']::public.household_role[]));
create policy categories_select_member on public.categories for select to authenticated using (public.is_household_member(household_id));
create policy categories_manage_admin on public.categories for all to authenticated using (public.has_household_role(household_id, array['owner','admin']::public.household_role[])) with check (public.has_household_role(household_id, array['owner','admin']::public.household_role[]));
create policy products_select_member on public.products for select to authenticated using (public.is_household_member(household_id));
create policy products_manage_admin on public.products for all to authenticated using (public.has_household_role(household_id, array['owner','admin']::public.household_role[])) with check (public.has_household_role(household_id, array['owner','admin']::public.household_role[]));
create policy barcodes_select_member on public.product_barcodes for select to authenticated using (public.is_household_member(household_id));
create policy barcodes_manage_admin on public.product_barcodes for all to authenticated using (public.has_household_role(household_id, array['owner','admin']::public.household_role[])) with check (public.has_household_role(household_id, array['owner','admin']::public.household_role[]));
create policy balances_select_member on public.inventory_balances for select to authenticated using (public.is_household_member(household_id));
create policy transactions_select_member on public.inventory_transactions for select to authenticated using (public.is_household_member(household_id));

revoke all on all tables in schema public from anon;
revoke insert, update, delete on public.inventory_balances, public.inventory_transactions from authenticated;
grant select on public.households, public.household_members, public.storage_locations, public.categories, public.products, public.product_barcodes, public.inventory_balances, public.inventory_transactions to authenticated;
grant insert, update, delete on public.households, public.household_members, public.storage_locations, public.categories, public.products, public.product_barcodes to authenticated;

create function public.create_household_with_defaults(p_name text)
returns public.households
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_user_id uuid := auth.uid();
  v_household public.households;
begin
  if v_user_id is null then
    raise exception using errcode = '42501', message = 'authentication_required';
  end if;
  if length(btrim(p_name)) not between 1 and 100 then
    raise exception using errcode = '22023', message = 'invalid_household_name';
  end if;

  insert into public.households(name, created_by) values (btrim(p_name), v_user_id) returning * into v_household;
  insert into public.household_members(household_id, user_id, role) values (v_household.id, v_user_id, 'owner');
  insert into public.storage_locations(household_id, name, icon, sort_order)
  values (v_household.id, 'Spíž', 'building-warehouse', 10), (v_household.id, 'Sklep', 'door', 20);
  return v_household;
end;
$$;

revoke all on function public.create_household_with_defaults(text) from public, anon;
grant execute on function public.create_household_with_defaults(text) to authenticated;

create function public.apply_inventory_change(
  p_household_id uuid,
  p_product_id uuid,
  p_storage_location_id uuid,
  p_delta numeric,
  p_reason text,
  p_client_operation_id uuid,
  p_barcode_id uuid default null
)
returns table(transaction_id uuid, new_quantity numeric(12,3), was_already_applied boolean)
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_user_id uuid := auth.uid();
  v_existing public.inventory_transactions;
  v_current numeric(12,3);
  v_transaction_id uuid;
begin
  if v_user_id is null then raise exception using errcode = '42501', message = 'authentication_required'; end if;
  if not public.is_household_member(p_household_id, v_user_id) then raise exception using errcode = '42501', message = 'household_access_denied'; end if;
  if p_delta = 0 then raise exception using errcode = '22023', message = 'zero_inventory_change'; end if;
  if p_client_operation_id is null then raise exception using errcode = '22023', message = 'client_operation_id_required'; end if;
  if length(btrim(p_reason)) not between 1 and 100 then raise exception using errcode = '22023', message = 'invalid_reason'; end if;

  perform pg_advisory_xact_lock(hashtextextended(v_user_id::text || ':' || p_client_operation_id::text, 0));
  select * into v_existing from public.inventory_transactions
  where created_by = v_user_id and client_operation_id = p_client_operation_id;
  if found then
    if v_existing.household_id <> p_household_id or v_existing.product_id <> p_product_id or v_existing.storage_location_id <> p_storage_location_id or v_existing.delta <> p_delta or v_existing.barcode_id is distinct from p_barcode_id then
      raise exception using errcode = '22023', message = 'client_operation_id_payload_mismatch';
    end if;
    return query select v_existing.id, v_existing.resulting_quantity, true;
    return;
  end if;

  if not exists (select 1 from public.products p where p.household_id = p_household_id and p.id = p_product_id and p.is_active) then
    raise exception using errcode = '23503', message = 'invalid_product';
  end if;
  if not exists (select 1 from public.storage_locations l where l.household_id = p_household_id and l.id = p_storage_location_id and l.is_active) then
    raise exception using errcode = '23503', message = 'invalid_storage_location';
  end if;
  if p_barcode_id is not null and not exists (select 1 from public.product_barcodes b where b.household_id = p_household_id and b.product_id = p_product_id and b.id = p_barcode_id and b.is_active) then
    raise exception using errcode = '23503', message = 'invalid_barcode';
  end if;

  insert into public.inventory_balances(household_id, product_id, storage_location_id, quantity)
  values (p_household_id, p_product_id, p_storage_location_id, 0)
  on conflict (household_id, product_id, storage_location_id) do nothing;

  select quantity into v_current from public.inventory_balances
  where household_id = p_household_id and product_id = p_product_id and storage_location_id = p_storage_location_id
  for update;

  v_current := v_current + p_delta;
  if v_current < 0 then raise exception using errcode = '22003', message = 'insufficient_stock'; end if;

  update public.inventory_balances set quantity = v_current
  where household_id = p_household_id and product_id = p_product_id and storage_location_id = p_storage_location_id;

  insert into public.inventory_transactions(household_id, product_id, storage_location_id, barcode_id, delta, resulting_quantity, reason, client_operation_id, created_by)
  values (p_household_id, p_product_id, p_storage_location_id, p_barcode_id, p_delta, v_current, btrim(p_reason), p_client_operation_id, v_user_id)
  returning id into v_transaction_id;

  return query select v_transaction_id, v_current, false;
end;
$$;

revoke all on function public.apply_inventory_change(uuid, uuid, uuid, numeric, text, uuid, uuid) from public, anon;
grant execute on function public.apply_inventory_change(uuid, uuid, uuid, numeric, text, uuid, uuid) to authenticated;

create view public.inventory_product_overview
with (security_invoker = true)
as
select
  p.household_id,
  p.id as product_id,
  p.name,
  c.name as category_name,
  p.stock_unit,
  p.minimum_quantity,
  coalesce(sum(b.quantity), 0)::numeric(12,3) as total_quantity,
  coalesce(jsonb_agg(jsonb_build_object('locationId', b.storage_location_id, 'locationName', l.name, 'quantity', b.quantity) order by l.sort_order, l.name) filter (where b.storage_location_id is not null), '[]'::jsonb) as locations,
  p.default_location_id,
  p.thumbnail_path as thumbnail_url,
  p.is_active
from public.products p
left join public.categories c on c.household_id = p.household_id and c.id = p.category_id
left join public.inventory_balances b on b.household_id = p.household_id and b.product_id = p.id
left join public.storage_locations l on l.household_id = b.household_id and l.id = b.storage_location_id
group by p.household_id, p.id, c.name;

grant select on public.inventory_product_overview to authenticated;
revoke all on public.inventory_product_overview from anon;
