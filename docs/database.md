# Databáze a bezpečnost

Schema je v `supabase/migrations`. Všechny veřejné aplikační tabulky mají RLS. Složené cizí klíče s `household_id` zabraňují propojení produktu, kategorie, barcode, místa nebo balance z různých domácností. Názvy kategorií a míst jsou v domácnosti unikátní bez ohledu na velikost písmen; aktivní barcode je unikátní jako text.

`create_household_with_defaults`, `apply_inventory_change` a funkčně zaměřená katalogová/nákupní RPC jsou `SECURITY DEFINER` s prázdným explicitním `search_path`, minimálními granty a vlastní kontrolou `auth.uid()`. Balances a transakce nemají klientské DML granty. Idempotence používá unikátní `(created_by, client_operation_id)` i transakční advisory lock.

`attach_product_barcode` a transakční `create_product_with_barcode` jsou dostupné všem členům pouze v jejich domácnosti. Současný duplicate race vrátí existující barcode a nevytvoří osiřelý produkt. Owner/admin používají samostatná `save_catalog_*` RPC; trigger vynutí auditní identitu a nedovolí podvrhnout `created_by`. Kategorie a skladová místa mohou mít pouze jednu z přednastavených barev UI (nebo žádnou), což vynucuje databázový constraint. Změna skladové jednotky s historií a deaktivace neprázdného místa jsou odmítnuté i na serveru. `shopping_list_items` vynucuje právě jednu z vazeb produkt/vlastní text a má member RLS. Realtime publikace obsahuje pouze balances, immutable transactions a shopping items.

Bucket `product-thumbnails` je privátní. Objekt má cestu `{householdId}/{productId}/{fileId}.webp`; member smí číst pouze vlastní household, zápis a odstranění smí owner/admin. V databázi se uchovává jen cesta. Při nahrazení se nejdřív nahraje nový objekt a aktualizuje produkt, až potom se uklízí starý.

## Lokální seed

`supabase db reset` vloží pouze lokální účet `demo@pantry.local`, identitu, jednu českou domácnost, Spíž, Sklep, kategorie, produkty, více kódů pro rýži a zůstatky. Účet se zakládá přímo do lokálního `auth` schématu pouze proto, aby byl seed deterministický po resetu. Tento postup ani heslo se nesmí použít v hostovaném/produkčním projektu; produkční uživatelé vznikají výhradně přes Supabase Auth API.
