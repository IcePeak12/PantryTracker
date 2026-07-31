alter table public.categories add column if not exists color text;
alter table public.storage_locations add column if not exists color text;

do $$ begin
  if not exists (select 1 from pg_constraint where conname = 'categories_color_check' and conrelid = 'public.categories'::regclass) then
    alter table public.categories add constraint categories_color_check check (color is null or color in ('blue','azure','indigo','purple','pink','red','orange','yellow','lime','green','teal','cyan'));
  end if;
  if not exists (select 1 from pg_constraint where conname = 'storage_locations_color_check' and conrelid = 'public.storage_locations'::regclass) then
    alter table public.storage_locations add constraint storage_locations_color_check check (color is null or color in ('blue','azure','indigo','purple','pink','red','orange','yellow','lime','green','teal','cyan'));
  end if;
end $$;

create or replace view public.catalog_location_overview with (security_invoker=true) as
select l.household_id,l.id location_id,l.name,l.icon,l.sort_order,l.is_active,coalesce(sum(b.quantity),0)::numeric(12,3) total_quantity,l.color
from public.storage_locations l left join public.inventory_balances b on b.household_id=l.household_id and b.storage_location_id=l.id
group by l.household_id,l.id;
grant select on public.catalog_location_overview to authenticated;
revoke all on public.catalog_location_overview from anon;

create or replace function public.save_catalog_category(p_household_id uuid,p_category_id uuid,p_name text,p_icon text,p_color text,p_sort_order integer,p_is_active boolean)
returns uuid language plpgsql security definer set search_path='' as $$ declare v_id uuid; begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 if p_category_id is null then insert into public.categories(household_id,name,icon,color,sort_order,is_active) values(p_household_id,btrim(p_name),nullif(btrim(p_icon),''),nullif(btrim(p_color),''),p_sort_order,p_is_active) returning id into v_id;
 else update public.categories set name=btrim(p_name),icon=nullif(btrim(p_icon),''),color=nullif(btrim(p_color),''),sort_order=p_sort_order,is_active=p_is_active where household_id=p_household_id and id=p_category_id returning id into v_id; end if; return v_id; end $$;
revoke all on function public.save_catalog_category(uuid,uuid,text,text,text,integer,boolean) from public,anon;
grant execute on function public.save_catalog_category(uuid,uuid,text,text,text,integer,boolean) to authenticated;

create or replace function public.save_catalog_location(p_household_id uuid,p_location_id uuid,p_name text,p_icon text,p_color text,p_sort_order integer,p_is_active boolean)
returns uuid language plpgsql security definer set search_path='' as $$ declare v_id uuid; begin
 if not public.has_household_role(p_household_id,array['owner','admin']::public.household_role[]) then raise exception using errcode='42501',message='admin_required'; end if;
 if not p_is_active and p_location_id is not null and exists(select 1 from public.inventory_balances where household_id=p_household_id and storage_location_id=p_location_id and quantity>0) then raise exception using errcode='22023',message='nonempty_location'; end if;
 if p_location_id is null then insert into public.storage_locations(household_id,name,icon,color,sort_order,is_active) values(p_household_id,btrim(p_name),nullif(btrim(p_icon),''),nullif(btrim(p_color),''),p_sort_order,p_is_active) returning id into v_id;
 else update public.storage_locations set name=btrim(p_name),icon=nullif(btrim(p_icon),''),color=nullif(btrim(p_color),''),sort_order=p_sort_order,is_active=p_is_active where household_id=p_household_id and id=p_location_id returning id into v_id; end if; return v_id; end $$;
revoke all on function public.save_catalog_location(uuid,uuid,text,text,text,integer,boolean) from public,anon;
grant execute on function public.save_catalog_location(uuid,uuid,text,text,text,integer,boolean) to authenticated;
