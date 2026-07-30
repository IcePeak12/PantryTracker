-- Pouze lokální vývoj. Heslo je záměrně známé a nesmí být použito mimo `supabase start`.
do $$
declare
  v_user uuid := '11111111-1111-4111-8111-111111111111';
  v_household uuid := '22222222-2222-4222-8222-222222222222';
  v_pantry uuid := '33333333-3333-4333-8333-333333333331';
  v_cellar uuid := '33333333-3333-4333-8333-333333333332';
  v_food uuid := '44444444-4444-4444-8444-444444444441';
  v_drinks uuid := '44444444-4444-4444-8444-444444444442';
  v_rice uuid := '55555555-5555-4555-8555-555555555551';
  v_milk uuid := '55555555-5555-4555-8555-555555555552';
begin
  insert into auth.users(instance_id, id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at, confirmation_token, email_change, email_change_token_new, recovery_token)
  values ('00000000-0000-0000-0000-000000000000', v_user, 'authenticated', 'authenticated', 'demo@pantry.local', crypt('PantryDemo123!', gen_salt('bf')), now(), '{"provider":"email","providers":["email"]}', '{"name":"Demo"}', now(), now(), '', '', '', '')
  on conflict (id) do nothing;
  insert into auth.identities(id, user_id, provider_id, identity_data, provider, last_sign_in_at, created_at, updated_at)
  values (v_user, v_user, 'demo@pantry.local', jsonb_build_object('sub', v_user::text, 'email', 'demo@pantry.local'), 'email', now(), now(), now())
  on conflict (provider_id, provider) do nothing;

  insert into public.households(id, name, created_by) values (v_household, 'Domácnost Novákových', v_user);
  insert into public.household_members(household_id, user_id, role) values (v_household, v_user, 'owner');
  insert into public.storage_locations(id, household_id, name, icon, sort_order) values
    (v_pantry, v_household, 'Spíž', 'building-warehouse', 10),
    (v_cellar, v_household, 'Sklep', 'door', 20);
  insert into public.categories(id, household_id, name, icon, sort_order) values
    (v_food, v_household, 'Trvanlivé potraviny', 'bowl-spoon', 10),
    (v_drinks, v_household, 'Nápoje', 'bottle', 20);
  insert into public.products(id, household_id, name, category_id, stock_unit, minimum_quantity, default_location_id, created_by, updated_by) values
    (v_rice, v_household, 'Rýže dlouhozrnná', v_food, 'kg', 1, v_pantry, v_user, v_user),
    (v_milk, v_household, 'Polotučné mléko', v_drinks, 'piece', 2, v_cellar, v_user, v_user),
    ('55555555-5555-4555-8555-555555555553', v_household, 'Červená čočka', v_food, 'kg', .5, v_pantry, v_user, v_user);
  insert into public.product_barcodes(id, household_id, product_id, code, format, label, brand, package_quantity) values
    ('66666666-6666-4666-8666-666666666661', v_household, v_rice, '8591234567890', 'EAN-13', '1 kg', 'Česká chuť', 1),
    ('66666666-6666-4666-8666-666666666662', v_household, v_rice, '8591234567883', 'EAN-13', '500 g', 'Česká chuť', .5),
    ('66666666-6666-4666-8666-666666666663', v_household, v_milk, '8594001234567', 'EAN-13', '1 l', 'Mléko z farmy', 1);
  insert into public.inventory_balances(household_id, product_id, storage_location_id, quantity) values
    (v_household, v_rice, v_pantry, 2.5),
    (v_household, v_milk, v_cellar, 2),
    (v_household, '55555555-5555-4555-8555-555555555553', v_pantry, .25);
end;
$$;
