# Databáze a bezpečnost

Schema je v `supabase/migrations`. Všechny veřejné aplikační tabulky mají RLS. Složené cizí klíče s `household_id` zabraňují propojení produktu, kategorie, barcode, místa nebo balance z různých domácností. Názvy kategorií a míst jsou v domácnosti unikátní bez ohledu na velikost písmen; aktivní barcode je unikátní jako text.

`create_household_with_defaults` a `apply_inventory_change` jsou `SECURITY DEFINER` s prázdným explicitním `search_path`, minimálními granty a vlastní kontrolou `auth.uid()`. Balances a transakce nemají klientské DML granty. Idempotence používá unikátní `(created_by, client_operation_id)` i transakční advisory lock.

## Lokální seed

`supabase db reset` vloží pouze lokální účet `demo@pantry.local`, identitu, jednu českou domácnost, Spíž, Sklep, kategorie, produkty, více kódů pro rýži a zůstatky. Účet se zakládá přímo do lokálního `auth` schématu pouze proto, aby byl seed deterministický po resetu. Tento postup ani heslo se nesmí použít v hostovaném/produkčním projektu; produkční uživatelé vznikají výhradně přes Supabase Auth API.
