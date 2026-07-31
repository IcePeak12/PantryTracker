# Nasazení na Supabase a GitHub Pages

Workflow publikuje standalone Blazor WebAssembly PWA. Do artifactu se vloží pouze Supabase URL, publishable/anon key, base path a název aplikace. Tyto hodnoty nenahrazují RLS.

## 1. Vytvoření Supabase projektu

V Supabase Dashboard vytvořte projekt v požadovaném regionu. Bezpečně uložte údaje správce mimo repozitář. Do aplikace ani GitHub variables nikdy nevkládejte database password, JWT signing secret, `service_role`, `sb_secret_` ani management token.

## 2. Propojení Supabase CLI

Po instalaci CLI se přihlaste a propojte projekt:

```powershell
supabase login
supabase link --project-ref <project-ref>
```

Příkaz vyžaduje ruční autorizaci. Do Git historie neukládejte obsah `supabase/.temp` ani lokální `.env`.

## 3. Migrace

Nejdřív ověřte lokální stack a potom aplikujte dopředné migrace:

```powershell
supabase db reset
supabase test db --workdir supabase
supabase db push
```

V Dashboardu ručně zkontrolujte RLS, grants, Storage bucket a Realtime publication. Produkční migraci nemažte ani nepřepisujte; oprava je nová migrace.

## 4. Auth URL

V Authentication → URL Configuration nastavte:

- Site URL na výslednou HTTPS Pages URL, například `https://<owner>.github.io/<repository>/`;
- Redirect URLs pro stejný základ a `/auth/callback`, `/forgot-password` a reset callback používaný aplikací;
- při custom domain také `https://<domain>/` a odpovídající callbacky;
- email confirmation podle produkční politiky a šablony odkazující na povolenou HTTPS URL.

Registraci, potvrzení e-mailu a reset hesla ověřte ručně. Wildcard redirect používejte pouze tam, kde je nezbytný a omezený na vlastní doménu.

## 5. GitHub Repository Variables

V Settings → Secrets and variables → Actions → Variables nastavte:

- `SUPABASE_URL` – veřejná HTTPS URL projektu;
- `SUPABASE_PUBLISHABLE_KEY` – pouze publishable/anon key;
- `APP_NAME` – volitelný produkční název;
- `PAGES_BASE_PATH` – volitelně jediný override, například `/PantryTracker/`;
- `CUSTOM_DOMAIN` – volitelná doména bez protokolu; vynutí base `/` a vytvoří `CNAME`.

Bez custom domain workflow odvodí base path z názvu repozitáře. Název není natvrdo duplikovaný. Konfigurační skript odmítne privilegovaný klíč.

## 6. Zapnutí Pages

V Settings → Pages zvolte Source „GitHub Actions“. Ověřte, že repository dovoluje oficiální actions použité ve workflow a že environment `github-pages` má požadovaná ochranná pravidla.

## 7. První deploy

Push do `main` spustí `.github/workflows/deploy-pages.yml`: checkout, .NET 10.0.201, Node 24, `npm ci`, frontend a Pages testy, restore, format, Release build/test, Playwright, publish, konfiguraci base/SPA fallback a oficiální upload/deploy Pages artifactu. Publish záměrně neběží s `--no-build`, protože build targety .NET 10 nahrazují fingerprint placeholder v `index.html`; konfigurační skript deploy zastaví, pokud by placeholder zůstal nezpracovaný. Po vložení produkční konfigurace přepočítá její SHA-256 hodnoty v service-worker manifestu a změní verzi PWA cache.

PR a ostatní branche používají `.github/workflows/ci.yml`; při selhání nahrají TRX, trace, screenshot a Playwright report.

## 8. Ověření

Na výsledné HTTPS URL ověřte:

1. manifest vrací 200 a aplikaci lze nainstalovat;
2. service worker má scope pod správným base path a offline reload zobrazí shell;
3. přímé otevření a refresh `/repository/admin` skončí v Blazor routeru přes `404.html`;
4. nepřihlášený přístup skončí na `/repository/login?returnUrl=…`, nikoli na kořenovém `/login`;
5. update zobrazí banner a po potvrzení načte novou verzi;
6. Auth callbacky se vracejí na správnou route;
7. REST/Auth/Storage/Realtime odpovědi nejsou v Cache Storage;
8. Tabler Food ikony se načítají z `assets/tabler-food/` bez duplicitního segmentu `assets` v URL;
9. cizí household a přímý REST zápis odmítne RLS/RPC.

## 9. Rollback

Redeployujte poslední ověřený commit přes workflow dispatch nebo revert aplikačního commitu. PWA cache je verzovaná asset manifestem a při aktivaci odstraní staré cache. Databázi nevracejte mazáním aplikované migrace; použijte backup a novou dopřednou opravnou migraci. Před každou rizikovou změnou ověřte dostupný Supabase backup.

## 10. Custom domain

Nastavte `CUSTOM_DOMAIN`, přidejte DNS záznamy doporučené GitHub Pages, spusťte deploy a v Pages potvrďte doménu a „Enforce HTTPS“. Aktualizujte Supabase Site URL i redirect URLs. Custom domain používá `<base href="/">`; repository Pages používá odvozený `/<repository>/`.

## Lokální Release kontrola

```powershell
npm ci --prefix src/PantryTracker.App
npm run build --prefix src/PantryTracker.App
npm test --prefix src/PantryTracker.App
dotnet restore PantryTracker.slnx --locked-mode
dotnet build PantryTracker.slnx -c Release --no-restore
dotnet test PantryTracker.slnx -c Release --no-build --no-restore
dotnet publish src/PantryTracker.App/PantryTracker.App.csproj -c Release --no-restore -o artifacts/publish
```

Konfiguraci artifactu lze lokálně ověřit pouze s neprodukčními bezpečnými hodnotami přes `node scripts/configure-pages.mjs artifacts/publish/wwwroot`. Kroky v Supabase Dashboard a GitHub Settings jsou vždy ruční.
