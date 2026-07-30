# Vývoj

Před změnou přečtěte kořenový `AGENTS.md`. Přímé závislosti se přesně připínají v `Directory.Packages.props` a `package.json`.

## Frontend assety

Zdrojové CSS je v menších souborech `assets/styles`; `esbuild` zabalí Tabler a vlastní styly do `wwwroot/assets/app.css`. JS modul v `assets/js/app.js` izoluje local storage, connectivity, focus trap a ZXing. Nepoužívají se CDN.

```powershell
npm ci --prefix src/PantryTracker.App
npm run watch --prefix src/PantryTracker.App
```

## Supabase konfigurace

`Supabase:Url` a `Supabase:PublishableKey` se čtou z Blazor konfigurace. Prázdná konfigurace vede na českou diagnostiku při auth operaci, ne na nekonečný loading. Publishable/anon key je veřejný klientský údaj; oprávnění musí vždy vynucovat RLS. `service_role` je validací odmítnut.

## Běžný cyklus

```powershell
dotnet restore
npm ci --prefix src/PantryTracker.App
npm run build --prefix src/PantryTracker.App
dotnet build --no-restore
dotnet test --no-build
```

Při změně databáze přidejte novou časově označenou migraci; neměňte již nasazenou migraci. Po funkční změně aktualizujte specifikaci a příslušnou technickou dokumentaci.
