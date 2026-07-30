# PantryTracker

Produkčně orientovaný základ mobile-first PWA pro evidenci domácích zásob. Aplikace používá standalone Blazor WebAssembly na .NET 10, Tabler, Supabase a statický hosting GitHub Pages. Podporuje barcode scanner, centralizovaný household realtime a omezený offline snapshot s idempotentní frontou skladových změn. UI je v češtině.

## Požadavky

- .NET SDK 10.0.201 nebo kompatibilní patch podle `global.json`
- Node.js 24+ (Node 22 aktuálně sestaví assety s engine warningem tranzitivního ZXing balíčku)
- pro lokální databázi Supabase CLI a běžící Docker

## První spuštění

Z kořene repozitáře:

```powershell
dotnet restore
Set-Location src/PantryTracker.App
npm ci
npm run build
Set-Location ../..
dotnet run --project src/PantryTracker.App
```

Aplikace je dostupná na URL vypsané příkazem `dotnet run`. Pro lokální Supabase doplňte publishable/anon klíč do ignorovaného souboru `src/PantryTracker.App/wwwroot/appsettings.Development.local.json`, nebo upravte vývojovou konfiguraci pouze lokálně. Nikdy nepoužívejte `service_role` klíč.

## Přesné příkazy

```powershell
# NuGet restore
dotnet restore

# npm instalace z lock souboru
npm ci --prefix src/PantryTracker.App

# frontend assety
npm run build --prefix src/PantryTracker.App

# celé řešení
dotnet build --no-restore

# JS, Core a komponentové testy
npm test --prefix src/PantryTracker.App
dotnet test --no-build
npm run test:browser --prefix src/PantryTracker.App

# lokální spuštění standalone WASM
dotnet run --project src/PantryTracker.App
```

Pokud je dostupný Supabase CLI a Docker:

```powershell
supabase start --workdir supabase
supabase db reset --workdir supabase
supabase test db --workdir supabase
```

Vývojový účet po `db reset`: `demo@pantry.local` / `PantryDemo123!`. Patří výhradně k lokálnímu seedu.

## Struktura

- `src/PantryTracker.App` – Blazor WASM PWA, Razor UI a izolovaný JS interop.
- `src/PantryTracker.Core` – modely, pravidla a aplikační rozhraní bez Blazoru/Supabase.
- `src/PantryTracker.Supabase` – autentizační a databázové adaptéry.
- `tests/PantryTracker.Tests` – xUnit a bUnit.
- `supabase` – CLI konfigurace, SQL migrace, seed a pgTAP.
- `docs` – produktová, technická a provozní dokumentace.

Další informace jsou v [architektuře](docs/architecture.md), [vývoji](docs/development.md), [testování](docs/testing.md) a [nasazení](docs/deployment.md).
