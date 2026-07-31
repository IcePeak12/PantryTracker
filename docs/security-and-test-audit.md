# Bezpečnostní a testovací audit

Audit proveden 30. 7. 2026 nad aktuální pracovní kopií. „Staticky ověřeno“ neznamená, že proběhl test proti běžící databázi.

| Kontrola | Výsledek | Důkaz / náprava | Zbývající riziko |
|---|---|---|---|
| Privilegované klíče | Ověřeno | regex kontrola tracked souborů i `git log -p`: 0 hodnot typu service JWT, `sb_secret_` nebo service-role key; verzované appsettings jsou prázdné | publishable key je záměrně vložen až CI |
| Klientská konfigurace | Ověřeno | `SupabaseConfiguration.Validate` odmítá service role a secret prefix; CI skript totéž | RLS zůstává skutečnou autoritou |
| Přímé Supabase použití v Razor | Ověřeno | 0 výskytů; adapter je v `PantryTracker.Supabase` | žádné |
| Raw HTML a CDN | Ověřeno | 0 `MarkupString`/raw HTML, 0 neřízených CDN; Node pipeline test | audit neřeší budoucí dynamický obsah |
| RLS a household izolace | Staticky ověřeno, runtime neověřen | migrace zapínají RLS na 9 aplikačních tabulkách; policies/RPC kontrolují membership; pgTAP má 54 assertions | pgTAP nebyl spuštěn bez Supabase CLI a Docker engine |
| Role a CRUD | Staticky ověřeno | member/anon/admin/owner policies, member RPC a cizí household testy v pgTAP | plná CRUD matice vyžaduje lokální DB běh |
| Inventory integrita | Staticky ověřeno | balance bez DML, immutable transaction, row lock, advisory idempotence, negative-stock check | concurrent test vyžaduje běžící PostgreSQL |
| `created_by` | Implementováno, runtime neověřen | audit trigger vynutí `auth.uid()` a pgTAP zkouší spoof | čeká na pgTAP |
| Duplicate barcode | Implementováno, runtime neověřen | RPC zachytí unique race, vrátí existující kód a odstraní nový osiřelý produkt | čeká na pgTAP concurrency běh |
| Storage | Staticky ověřeno | privátní bucket, household/product path policies, 1 MB a MIME limit | cizí storage path nebyl runtime otestován |
| SECURITY DEFINER | Staticky ověřeno | funkce mají explicitní prázdný `search_path`, vlastní auth/role kontroly a omezené granty | čeká na DB test |
| Frontend závislosti | Ověřeno | `npm audit`: 0 zranitelností; `npm outdated`: žádné přímé npm update | ZXing vyžaduje Node 24 pro install; CI používá Node 24 |
| NuGet zranitelnosti | Ověřeno | `dotnet list package --vulnerable --include-transitive`: 0 | některé bezpečné transitive/test balíčky mají novější verzi; major upgrade nebyl proveden bez regresního cyklu |
| .NET testy | Ověřeno | Release: 78/78 včetně bezpečného base-relative `returnUrl`, atomické obnovy auth stavu, prázdné úspěšné RPC odpovědi, automatického dokončení bootstrapu a výchozího místa | neobsahují skutečný browser/Supabase transport |
| Node testy | Ověřeno | 9/9 včetně mobilního image fallbacku a kontroly Pages base path/SRI hashů | IndexedDB je primárně kryt přes aplikační fake store |
| Browser smoke | Částečně ověřeno | 3/3 mobilní Chromium: login validace, auth redirect, PWA manifest | onboarding, katalog, fake scanner, offline a role UI nejsou automatizované v browseru |
| CI | Implementováno | PR workflow: npm, format, Release build/test, Playwright, failure artifacts | DB test není v CI, dokud není spolehlivý local stack |

Kontrola aktuálnosti našla novější major verze testovacích a identity balíčků a malé transitive aktualizace Supabase. Neproběhl nekontrolovaný upgrade: aktuální přímé runtime balíčky nemají hlášenou zranitelnost a změna majoru vyžaduje samostatný kompatibilitní úkol.
