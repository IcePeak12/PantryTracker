-- Scanner/catalog, thumbnails and shopping list extension.

create table public.shopping_list_items (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references public.households(id) on delete cascade,
  product_id uuid,
  custom_text text,
  requested_quantity numeric(12,3) not null default 1 check (requested_quantity > 0),
  unit public.stock_unit not null default 'piece',
  completed boolean not null default false,
  created_by uuid not null references auth.users(id) on delete restrict,
  completed_by uuid references auth.users(id) on delete restrict,
  created_at timestamptz not null default now(),
  completed_at timestamptz,
  sort_order integer not null default 0,
  unique (household_id, id),
  foreign key (household_id, product_id) references public.products(household_id, id) on delete restrict,
  check ((product_id is not null) <> (custom_text is not null)),
  check (custom_text is null or length(btrim(custom_text)) between 1 and 200),
  check ((completed and completed_at is not null and completed_by is not null) or (not completed and completed_at is null and completed_by is null))
);
create index shopping_list_items_household_state_idx on public.shopping_list_items (household_id, completed, sort_order, created_at desc);
create index shopping_list_items_product_idx on public.shopping_list_items (household_id, product_id) where product_id is not null and not completed;
alter table public.shopping_list_items enable row level security;
create policy shopping_items_member_select on public.shopping_list_items for select to authenticated using (public.is_household_member(household_id));
revoke all on public.shopping_list_items from anon;
grant select on public.shopping_list_items to authenticated;

create function public.attach_product_barcode(
  p_household_id uuid, p_product_id uuid, p_code text, p_format text,
  p_package_quantity numeric, p_brand text default null, p_label text default null)
returns table(product_id uuid, barcode_id uuid, barcode_already_exists boolean)
language plpgsql security definer set search_path = '' as $$
declare v_id uuid; v_product_id uuid;
begin
  if auth.uid() is null or not public.is_household_member(p_household_id) then raise exception using errcode='42501', message='household_access_denied'; end if;
  if length(btrim(p_code)) not between 1 and 128 then raise exception using errcode='22023', message='invalid_barcode'; end if;
  if p_package_quantity <= 0 then raise exception using errcode='22023', message='invalid_package_quantity'; end if;
  if not exists(select 1 from public.products where household_id=p_household_id and id=p_product_id) then raise exception using errcode='23503', message='invalid_product'; end if;
  begin
    insert into public.product_barcodes(household_id,product_id,code,format,package_quantity,brand,label)
    values(p_household_id,p_product_id,btrim(p_code),p_format::public.barcode_format,p_package_quantity,nullif(btrim(p_brand),''),nullif(btrim(p_label),'')) returning id into v_id;
    return query select p_product_id,v_id,false;
  exception when unique_violation then
    select b.product_id,b.id into strict v_product_id,v_id from public.product_barcodes b
    where b.household_id=p_household_id and b.code=btrim(p_code) and b.is_active;
    return query select v_product_id,v_id,true;
  end;
end $$;
revoke all on function public.attach_product_barcode(uuid,uuid,text,text,numeric,text,text) from public,anon;
grant execute on function public.attach_product_barcode(uuid,uuid,text,text,numeric,text,text) to authenticated;

create function public.create_product_with_barcode(
  p_household_id uuid, p_product_name text, p_category_id uuid, p_stock_unit text,
  p_package_quantity numeric, p_default_location_id uuid, p_minimum_quantity numeric,
  p_code text, p_format text, p_brand text default null, p_label text default null)
returns table(product_id uuid, barcode_id uuid, barcode_already_exists boolean)
language plpgsql security definer set search_path = '' as $$
declare v_product uuid; v_barcode uuid; v_user uuid:=auth.uid();
begin
  if v_user is null or not public.is_household_member(p_household_id,v_user) then raise exception using errcode='42501', message='household_access_denied'; end if;
  if length(btrim(p_product_name)) not between 1 and 200 then raise exception using errcode='22023', message='invalid_product_name'; end if;
  if length(btrim(p_code)) not between 1 and 128 or p_package_quantity<=0 or coalesce(p_minimum_quantity,0)<0 then raise exception using errcode='22023', message='invalid_product_barcode'; end if;
  if not exists(select 1 from public.storage_locations where household_id=p_household_id and id=p_default_location_id and is_active) then raise exception using errcode='23503', message='invalid_storage_location'; end if;
  if p_category_id is not null and not exists(select 1 from public.categories where household_id=p_household_id and id=p_category_id) then raise exception using errcode='23503', message='invalid_category'; end if;
  insert into public.products(household_id,name,category_id,stock_unit,minimum_quantity,default_location_id,created_by,updated_by)
  values(p_household_id,btrim(p_product_name),p_category_id,p_stock_unit::public.stock_unit,coalesce(p_minimum_quantity,0),p_default_location_id,v_user,v_user) returning id into v_product;
  begin
    insert into public.product_barcodes(household_id,product_id,code,format,package_quantity,brand,label)
    values(p_household_id,v_product,btrim(p_code),p_format::public.barcode_format,p_package_quantity,nullif(btrim(p_brand),''),nullif(btrim(p_label),'')) returning id into v_barcode;
    return query select v_product,v_barcode,false;
  exception when unique_violation then
    delete from public.products where household_id=p_household_id and id=v_product;
    select b.product_id,b.id into strict v_product,v_barcode from public.product_barcodes b
    where b.household_id=p_household_id and b.code=btrim(p_code) and b.is_active;
    return query select v_product,v_barcode,true;
  end;
end $$;
revoke all on function public.create_product_with_barcode(uuid,text,uuid,text,numeric,uuid,numeric,text,text,text,text) from public,anon;
grant execute on function public.create_product_with_barcode(uuid,text,uuid,text,numeric,uuid,numeric,text,text,text,text) to authenticated;

create view public.catalog_product_overview with (security_invoker=true) as
select p.household_id,p.id product_id,p.name,p.category_id,p.stock_unit,p.minimum_quantity,p.default_location_id,p.thumbnail_path,p.is_active,
 coalesce(sum(b.quantity),0)::numeric(12,3) total_quantity,
 exists(select 1 from public.inventory_transactions t where t.household_id=p.household_id and t.product_id=p.id) has_transactions
from public.products p left join public.inventory_balances b on b.household_id=p.household_id and b.product_id=p.id
group by p.household_id,p.id;
grant select on public.catalog_product_overview to authenticated; revoke all on public.catalog_product_overview from anon;

create view public.catalog_location_overview with (security_invoker=true) as
select l.household_id,l.id location_id,l.name,l.icon,l.sort_order,l.is_active,coalesce(sum(b.quantity),0)::numeric(12,3) total_quantity
from public.storage_locations l left join public.inventory_balances b on b.household_id=l.household_id and b.storage_location_id=l.id
group by l.household_id,l.id;
grant select on public.catalog_location_overview to authenticated; revoke all on public.catalog_location_overview from anon;

create function public.enforce_product_audit_identity()
returns trigger language plpgsql set search_path='' as $$
begin
 if auth.uid() is null then raise exception using errcode='42501',message='authentication_required'; end if;
 if tg_op='INSERT' then new.created_by:=auth.uid(); else new.created_by:=old.created_by; end if;
 new.updated_by:=auth.uid();
 return new;
end $$;
create trigger products_enforce_audit_identity before insert or update on public.products
for each row execute function public.enforce_product_audit_identity();

create function public.save_catalog_product(p_household_id uuid,p_product_id uuid,p_name text,p_category_id uuid,p_stock_unit text,p_minimum_quantity numeric,p_default_location_id uuid,p_is_active boolean)
returns void language plpgsql security definer set search_path='' as $$
declare v_old public.products;
begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 select * into strict v_old from public.products where household_id=p_household_id and id=p_product_id for update;
 if v_old.stock_unit<>p_stock_unit::public.stock_unit and (exists(select 1 from public.inventory_balances where household_id=p_household_id and product_id=p_product_id and quantity<>0) or exists(select 1 from public.inventory_transactions where household_id=p_household_id and product_id=p_product_id)) then raise exception using errcode='22023',message='stock_unit_change_forbidden'; end if;
 update public.products set name=btrim(p_name),category_id=p_category_id,stock_unit=p_stock_unit::public.stock_unit,minimum_quantity=p_minimum_quantity,default_location_id=p_default_location_id,is_active=p_is_active,updated_by=auth.uid() where household_id=p_household_id and id=p_product_id;
end $$;
revoke all on function public.save_catalog_product(uuid,uuid,text,uuid,text,numeric,uuid,boolean) from public,anon; grant execute on function public.save_catalog_product(uuid,uuid,text,uuid,text,numeric,uuid,boolean) to authenticated;

create function public.save_catalog_barcode(p_household_id uuid,p_barcode_id uuid,p_product_id uuid,p_code text,p_format text,p_brand text,p_label text,p_package_quantity numeric,p_is_active boolean)
returns uuid language plpgsql security definer set search_path='' as $$
declare v_id uuid;
begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 if p_package_quantity<=0 then raise exception using errcode='22023',message='invalid_package_quantity'; end if;
 if p_barcode_id is null then insert into public.product_barcodes(household_id,product_id,code,format,brand,label,package_quantity,is_active) values(p_household_id,p_product_id,btrim(p_code),p_format::public.barcode_format,nullif(btrim(p_brand),''),nullif(btrim(p_label),''),p_package_quantity,p_is_active) returning id into v_id;
 else update public.product_barcodes set code=btrim(p_code),format=p_format::public.barcode_format,brand=nullif(btrim(p_brand),''),label=nullif(btrim(p_label),''),package_quantity=p_package_quantity,is_active=p_is_active where household_id=p_household_id and id=p_barcode_id returning id into v_id; end if;
 return v_id;
end $$;
revoke all on function public.save_catalog_barcode(uuid,uuid,uuid,text,text,text,text,numeric,boolean) from public,anon; grant execute on function public.save_catalog_barcode(uuid,uuid,uuid,text,text,text,text,numeric,boolean) to authenticated;

create function public.save_catalog_category(p_household_id uuid,p_category_id uuid,p_name text,p_icon text,p_sort_order integer,p_is_active boolean)
returns uuid language plpgsql security definer set search_path='' as $$ declare v_id uuid; begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 if p_category_id is null then insert into public.categories(household_id,name,icon,sort_order,is_active) values(p_household_id,btrim(p_name),nullif(btrim(p_icon),''),p_sort_order,p_is_active) returning id into v_id;
 else update public.categories set name=btrim(p_name),icon=nullif(btrim(p_icon),''),sort_order=p_sort_order,is_active=p_is_active where household_id=p_household_id and id=p_category_id returning id into v_id; end if; return v_id; end $$;
revoke all on function public.save_catalog_category(uuid,uuid,text,text,integer,boolean) from public,anon; grant execute on function public.save_catalog_category(uuid,uuid,text,text,integer,boolean) to authenticated;

create function public.save_catalog_location(p_household_id uuid,p_location_id uuid,p_name text,p_icon text,p_sort_order integer,p_is_active boolean)
returns uuid language plpgsql security definer set search_path='' as $$ declare v_id uuid; begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 if not p_is_active and p_location_id is not null and exists(select 1 from public.inventory_balances where household_id=p_household_id and storage_location_id=p_location_id and quantity>0) then raise exception using errcode='22023',message='nonempty_location'; end if;
 if p_location_id is null then insert into public.storage_locations(household_id,name,icon,sort_order,is_active) values(p_household_id,btrim(p_name),nullif(btrim(p_icon),''),p_sort_order,p_is_active) returning id into v_id;
 else update public.storage_locations set name=btrim(p_name),icon=nullif(btrim(p_icon),''),sort_order=p_sort_order,is_active=p_is_active where household_id=p_household_id and id=p_location_id returning id into v_id; end if; return v_id; end $$;
revoke all on function public.save_catalog_location(uuid,uuid,text,text,integer,boolean) from public,anon; grant execute on function public.save_catalog_location(uuid,uuid,text,text,integer,boolean) to authenticated;

create function public.add_shopping_list_item(p_household_id uuid,p_product_id uuid,p_custom_text text,p_requested_quantity numeric,p_unit text)
returns public.shopping_list_items language plpgsql security definer set search_path='' as $$ declare v_item public.shopping_list_items; begin
 if not public.is_household_member(p_household_id) then raise exception using errcode='42501',message='household_access_denied'; end if;
 if (p_product_id is null)=(nullif(btrim(p_custom_text),'') is null) or p_requested_quantity<=0 then raise exception using errcode='22023',message='invalid_shopping_item'; end if;
 if p_product_id is not null and not exists(select 1 from public.products where household_id=p_household_id and id=p_product_id) then raise exception using errcode='23503',message='invalid_product'; end if;
 insert into public.shopping_list_items(household_id,product_id,custom_text,requested_quantity,unit,created_by) values(p_household_id,p_product_id,nullif(btrim(p_custom_text),''),p_requested_quantity,p_unit::public.stock_unit,auth.uid()) returning * into v_item; return v_item; end $$;
revoke all on function public.add_shopping_list_item(uuid,uuid,text,numeric,text) from public,anon; grant execute on function public.add_shopping_list_item(uuid,uuid,text,numeric,text) to authenticated;

create function public.set_shopping_item_completed(p_household_id uuid,p_item_id uuid,p_completed boolean) returns void language plpgsql security definer set search_path='' as $$ begin
 if not public.is_household_member(p_household_id) then raise exception using errcode='42501',message='household_access_denied'; end if;
 update public.shopping_list_items set completed=p_completed,completed_by=case when p_completed then auth.uid() else null end,completed_at=case when p_completed then now() else null end where household_id=p_household_id and id=p_item_id; end $$;
create function public.delete_shopping_list_item(p_household_id uuid,p_item_id uuid) returns void language plpgsql security definer set search_path='' as $$ begin if not public.is_household_member(p_household_id) then raise exception using errcode='42501',message='household_access_denied'; end if; delete from public.shopping_list_items where household_id=p_household_id and id=p_item_id; end $$;
create function public.complete_shopping_items_for_product(p_household_id uuid,p_product_id uuid) returns void language plpgsql security definer set search_path='' as $$ begin if not public.is_household_member(p_household_id) then raise exception using errcode='42501',message='household_access_denied'; end if; update public.shopping_list_items set completed=true,completed_by=auth.uid(),completed_at=now() where household_id=p_household_id and product_id=p_product_id and not completed; end $$;
revoke all on function public.set_shopping_item_completed(uuid,uuid,boolean),public.delete_shopping_list_item(uuid,uuid),public.complete_shopping_items_for_product(uuid,uuid) from public,anon;
grant execute on function public.set_shopping_item_completed(uuid,uuid,boolean),public.delete_shopping_list_item(uuid,uuid),public.complete_shopping_items_for_product(uuid,uuid) to authenticated;

insert into storage.buckets(id,name,public,file_size_limit,allowed_mime_types) values('product-thumbnails','product-thumbnails',false,1048576,array['image/webp','image/jpeg']) on conflict(id) do update set public=false,file_size_limit=excluded.file_size_limit,allowed_mime_types=excluded.allowed_mime_types;
create policy product_thumbnails_read_member on storage.objects for select to authenticated using(bucket_id='product-thumbnails' and public.is_household_member(((storage.foldername(name))[1])::uuid));
create policy product_thumbnails_insert_admin on storage.objects for insert to authenticated with check(bucket_id='product-thumbnails' and public.has_household_role(((storage.foldername(name))[1])::uuid,array['owner','admin']::public.household_role[]));
create policy product_thumbnails_insert_own_created_product on storage.objects for insert to authenticated with check(
 bucket_id='product-thumbnails' and public.is_household_member(((storage.foldername(name))[1])::uuid)
 and exists(select 1 from public.products p where p.household_id=((storage.foldername(name))[1])::uuid and p.id=((storage.foldername(name))[2])::uuid and p.created_by=auth.uid())
);
create policy product_thumbnails_update_admin on storage.objects for update to authenticated using(bucket_id='product-thumbnails' and public.has_household_role(((storage.foldername(name))[1])::uuid,array['owner','admin']::public.household_role[])) with check(bucket_id='product-thumbnails' and public.has_household_role(((storage.foldername(name))[1])::uuid,array['owner','admin']::public.household_role[]));
create policy product_thumbnails_delete_admin on storage.objects for delete to authenticated using(bucket_id='product-thumbnails' and public.has_household_role(((storage.foldername(name))[1])::uuid,array['owner','admin']::public.household_role[]));
create policy product_thumbnails_delete_own_created_product on storage.objects for delete to authenticated using(
 bucket_id='product-thumbnails' and exists(select 1 from public.products p where p.household_id=((storage.foldername(name))[1])::uuid and p.id=((storage.foldername(name))[2])::uuid and p.created_by=auth.uid())
);

create function public.set_product_thumbnail_path(p_household_id uuid,p_product_id uuid,p_thumbnail_path text)
returns void language plpgsql security definer set search_path='' as $$ begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[])
    and not exists(select 1 from public.products p where p.household_id=p_household_id and p.id=p_product_id and p.created_by=auth.uid())
 then raise exception using errcode='42501',message='thumbnail_update_denied'; end if;
 if p_thumbnail_path is not null and p_thumbnail_path not like p_household_id::text||'/'||p_product_id::text||'/%' then raise exception using errcode='22023',message='invalid_thumbnail_path'; end if;
 update public.products set thumbnail_path=p_thumbnail_path,updated_by=auth.uid() where household_id=p_household_id and id=p_product_id;
 if not found then raise exception using errcode='23503',message='invalid_product'; end if;
end $$;
revoke all on function public.set_product_thumbnail_path(uuid,uuid,text) from public,anon;
grant execute on function public.set_product_thumbnail_path(uuid,uuid,text) to authenticated;

alter table public.inventory_balances replica identity full;
alter table public.inventory_transactions replica identity full;
alter table public.shopping_list_items replica identity full;

do $$ begin
  if not exists(select 1 from pg_publication_tables where pubname='supabase_realtime' and schemaname='public' and tablename='inventory_balances') then alter publication supabase_realtime add table public.inventory_balances; end if;
  if not exists(select 1 from pg_publication_tables where pubname='supabase_realtime' and schemaname='public' and tablename='inventory_transactions') then alter publication supabase_realtime add table public.inventory_transactions; end if;
  if not exists(select 1 from pg_publication_tables where pubname='supabase_realtime' and schemaname='public' and tablename='shopping_list_items') then alter publication supabase_realtime add table public.shopping_list_items; end if;
end $$;
