begin;
create extension if not exists pgtap with schema extensions;
select plan(30);

select has_table('public', 'households', 'households existuje');
select has_table('public', 'household_members', 'household_members existuje');
select has_table('public', 'storage_locations', 'storage_locations existuje');
select has_table('public', 'categories', 'categories existuje');
select has_table('public', 'products', 'products existuje');
select has_table('public', 'product_barcodes', 'product_barcodes existuje');
select has_table('public', 'inventory_balances', 'inventory_balances existuje');
select has_table('public', 'inventory_transactions', 'inventory_transactions existuje');
select has_index('public', 'storage_locations', 'storage_locations_household_name_ci_uidx', 'CI index míst existuje');
select has_index('public', 'categories', 'categories_household_name_ci_uidx', 'CI index kategorií existuje');
select has_index('public', 'product_barcodes', 'product_barcodes_active_code_uidx', 'unikátní aktivní barcode index existuje');
select col_has_check('public', 'inventory_balances', 'quantity', 'quantity má check constraint');
select has_function('public', 'create_household_with_defaults', array['text'], 'onboarding RPC existuje');
select has_function('public', 'apply_inventory_change', array['uuid','uuid','uuid','numeric','text','uuid','uuid'], 'skladová RPC existuje');

insert into auth.users(instance_id, id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at, confirmation_token, email_change, email_change_token_new, recovery_token)
values
('00000000-0000-0000-0000-000000000000','11111111-1111-4111-8111-111111111112','authenticated','authenticated','member@pantry.local',crypt('Test12345!',gen_salt('bf')),now(),'{}','{}',now(),now(),'','','',''),
('00000000-0000-0000-0000-000000000000','11111111-1111-4111-8111-111111111113','authenticated','authenticated','other@pantry.local',crypt('Test12345!',gen_salt('bf')),now(),'{}','{}',now(),now(),'','','','');
insert into public.household_members(household_id,user_id,role) values ('22222222-2222-4222-8222-222222222222','11111111-1111-4111-8111-111111111112','member');
insert into public.households(id,name,created_by) values ('22222222-2222-4222-8222-222222222223','Cizí domácnost','11111111-1111-4111-8111-111111111113');
insert into public.household_members(household_id,user_id,role) values ('22222222-2222-4222-8222-222222222223','11111111-1111-4111-8111-111111111113','owner');
insert into public.storage_locations(id,household_id,name) values ('33333333-3333-4333-8333-333333333339','22222222-2222-4222-8222-222222222223','Cizí místo');
insert into public.products(id,household_id,name,stock_unit,created_by,updated_by) values ('55555555-5555-4555-8555-555555555559','22222222-2222-4222-8222-222222222223','Cizí produkt','piece','11111111-1111-4111-8111-111111111113','11111111-1111-4111-8111-111111111113');
insert into public.product_barcodes(id,household_id,product_id,code) values ('66666666-6666-4666-8666-666666666669','22222222-2222-4222-8222-222222222223','55555555-5555-4555-8555-555555555559','FOREIGN-CODE');

set local role anon;
select is_empty('select * from public.households', 'anon nevidí domácnosti');
select throws_ok($$select public.create_household_with_defaults('Cizí')$$, '42501', 'authentication_required', 'anon nemůže onboarding');
reset role;

-- Member vidí jen svou domácnost, katalog neupraví, ale RPC použít může.
set local role authenticated;
select set_config('request.jwt.claim.sub', '11111111-1111-4111-8111-111111111112', true);
select results_eq('select count(*)::bigint from public.households', array[1::bigint], 'člen vidí vlastní domácnost');
select is_empty($$select id from public.households where id='22222222-2222-4222-8222-222222222223'$$, 'člen nevidí cizí domácnost');
select results_eq($$with changed as (update public.products set name=name where id='55555555-5555-4555-8555-555555555551' returning 1) select count(*)::bigint from changed$$, array[0::bigint], 'member běžně neupraví katalog');

select lives_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','33333333-3333-4333-8333-333333333331',1,'pgtap','77777777-7777-4777-8777-777777777771',null)$$, 'člen může zavolat RPC');
select results_eq($$select quantity from public.inventory_balances where product_id='55555555-5555-4555-8555-555555555551' and storage_location_id='33333333-3333-4333-8333-333333333331'$$, array[3.500::numeric], 'první operace změnila stav');
select lives_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','33333333-3333-4333-8333-333333333331',1,'pgtap','77777777-7777-4777-8777-777777777771',null)$$, 'opakovaná operace uspěje idempotentně');
select results_eq($$select quantity from public.inventory_balances where product_id='55555555-5555-4555-8555-555555555551' and storage_location_id='33333333-3333-4333-8333-333333333331'$$, array[3.500::numeric], 'idempotence nemění stav podruhé');
select lives_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','33333333-3333-4333-8333-333333333331',1,'pgtap 2','77777777-7777-4777-8777-777777777772',null)$$, 'jiná operace se provede');
select throws_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','33333333-3333-4333-8333-333333333331',-100,'pgtap','77777777-7777-4777-8777-777777777773',null)$$, '22003', 'insufficient_stock', 'nelze odebrat více než je skladem');
select throws_ok($$update public.inventory_transactions set reason='změna'$$, '42501', null, 'transakce nejdou běžně měnit');
select throws_ok($$delete from public.inventory_transactions$$, '42501', null, 'transakce nejdou běžně mazat');
select throws_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','99999999-9999-4999-8999-999999999999',1,'bad','77777777-7777-4777-8777-777777777774',null)$$, '23503', 'invalid_storage_location', 'cizí/neznámé místo se odmítne');
select throws_ok($$select * from public.apply_inventory_change('22222222-2222-4222-8222-222222222222','55555555-5555-4555-8555-555555555551','33333333-3333-4333-8333-333333333331',1,'bad','77777777-7777-4777-8777-777777777775','66666666-6666-4666-8666-666666666669')$$, '23503', 'invalid_barcode', 'cizí barcode se odmítne');
reset role;

update public.household_members set role='admin' where household_id='22222222-2222-4222-8222-222222222222' and user_id='11111111-1111-4111-8111-111111111112';
set local role authenticated;
select set_config('request.jwt.claim.sub', '11111111-1111-4111-8111-111111111112', true);
select results_eq($$with changed as (update public.products set name=name where id='55555555-5555-4555-8555-555555555551' returning 1) select count(*)::bigint from changed$$, array[1::bigint], 'admin upraví produkt');
reset role;

select * from finish();
rollback;
