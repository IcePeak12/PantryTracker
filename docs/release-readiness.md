# Připravenost vydání

Stav k 30. 7. 2026: aplikace je sestavitelná a dostupné automatické sady procházejí, ale release nelze označit za plně produkčně ověřený bez databázových testů a ručního end-to-end ověření proti cílovému Supabase projektu.

## Ověřeno

- Release build bez warningů; 76/76 .NET testů, 9/9 Node testů (včetně zpracování mobilních obrázků a kontroly Pages/SRI) a 3/3 mobilní Playwright smoke testů.
- `dotnet format --verify-no-changes`, npm audit 0 a NuGet vulnerability report 0.
- auth restore/reentrantní navigace, role navigace v bUnit, Core inventory/barcode/shopping pravidla, realtime lifecycle, offline queue a PWA update.
- žádný secret-like service key v tracked souborech ani zjevně v Git historii; žádný Supabase SDK call z Razor komponent.

## Implementováno, ale neověřeno proti reálnému backendu

- 54 pgTAP assertions pro RLS, role, household izolaci, idempotenci, duplicate barcode, audit identity a realtime publication.
- Supabase Realtime reconnect mezi dvěma fyzickými zařízeními.
- Storage upload/policies a GitHub Pages artifact pod repository base path/custom domain.
- offline reload a následná synchronizace v reálném browseru se skutečnou session.

## Zbývá dokončit před produkčním vydáním

1. Spustit `supabase db reset` a `supabase test db --workdir supabase` na stroji se Supabase CLI a aktivním Docker enginem.
2. Doplnit nebo ručně provést autentizované browser scénáře: onboarding, přehled/filtry, známý a neznámý barcode přes fake adapter, create/add/remove, admin/member, offline snapshot.
3. Ověřit registraci, potvrzovací e-mail, reset hesla a obnovu session na cílovém projektu.
4. Ověřit dvě zařízení, reconnect, PWA install/update/offline shell a Storage na HTTPS Pages URL.
5. Zkontrolovat remote RLS/policies po `supabase db push` a potvrdit, že CI variables obsahují pouze klientské údaje.
6. Doplnit administrační UI pro správu členství a rolí; databázové policies roli chrání, ale aktuální `/admin` spravuje jen katalog, barcode, kategorie, místa a obrázky.

## Použité příkazy

```powershell
npm ci --prefix src/PantryTracker.App
npm run build --prefix src/PantryTracker.App
npm test --prefix src/PantryTracker.App
node --test scripts/*.test.mjs
dotnet restore PantryTracker.slnx --locked-mode
dotnet format PantryTracker.slnx --verify-no-changes --no-restore
dotnet build PantryTracker.slnx -c Release --no-restore
dotnet test PantryTracker.slnx -c Release --no-build --no-restore
npm run test:browser --prefix src/PantryTracker.App
npm audit --prefix src/PantryTracker.App
dotnet list PantryTracker.slnx package --vulnerable --include-transitive
dotnet publish src/PantryTracker.App/PantryTracker.App.csproj -c Release --no-build --no-restore -o artifacts/publish
```

Databázová sada nebyla spuštěna: Supabase CLI chybí a Docker engine není aktivní. To je kritická neuzavřená kontrola, nikoli úspěch.

## První nasazení a rollback

První nasazení proveďte podle [deployment.md](deployment.md): nejdřív remote migrace a Auth URL, potom chráněné repository variables a Pages workflow. Po deployi projděte výše uvedené ruční scénáře s testovací domácností. Rollback aplikace znamená redeploy posledního ověřeného commitu; databázové migrace se nevracejí mazáním historie, ale novou dopřednou opravnou migrací. Před rizikovou DB změnou vytvořte Supabase backup a ověřte obnovu.
