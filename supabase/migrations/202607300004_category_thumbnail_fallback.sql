create or replace view public.inventory_product_overview with (security_invoker=true) as
select
  p.household_id,
  p.id as product_id,
  p.name,
  c.name as category_name,
  p.stock_unit,
  p.minimum_quantity,
  coalesce(sum(b.quantity),0)::numeric(12,3) as total_quantity,
  coalesce(jsonb_agg(jsonb_build_object('locationId',b.storage_location_id,'locationName',l.name,'quantity',b.quantity) order by l.sort_order,l.name) filter (where b.storage_location_id is not null),'[]'::jsonb) as locations,
  p.default_location_id,
  p.thumbnail_path as thumbnail_url,
  p.is_active,
  c.icon as category_icon,
  c.color as category_color
from public.products p
left join public.categories c on c.household_id=p.household_id and c.id=p.category_id
left join public.inventory_balances b on b.household_id=p.household_id and b.product_id=p.id
left join public.storage_locations l on l.household_id=b.household_id and l.id=b.storage_location_id
group by p.household_id,p.id,c.name,c.icon,c.color;

grant select on public.inventory_product_overview to authenticated;
revoke all on public.inventory_product_overview from anon;
