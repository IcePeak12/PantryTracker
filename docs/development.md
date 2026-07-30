# Vývoj

Před změnou přečtěte kořenový `AGENTS.md`. Přímé závislosti se přesně připínají v `Directory.Packages.props` a `package.json`.

## Frontend assety

Zdrojové CSS je v menších souborech `assets/styles`; `esbuild` zabalí Tabler a vlastní styly do `wwwroot/assets/app.css`. JS entrypoint v `assets/js/app.js` skládá izolované moduly pro storage, connectivity, focus trap, ZXing scanner a zpracování thumbnails. Nepoužívají se CDN ani globální ZXing objekt.

Scanner vyžaduje HTTPS nebo localhost a reálné mobilní testování. `IBarcodeScanner` je transient, protože jeho vlastnictví je svázané s instancí `/scan`; komponenta jej při navigaci vždy zastaví a dispose. Volitelné zvukové/vibrační potvrzení musí zůstat podporově detekované a nesmí blokovat scan flow.

```powershell
npm ci --prefix src/PantryTracker.App
npm run watch --prefix src/PantryTracker.App
```

## Supabase konfigurace

`Supabase:Url` a `Supabase:PublishableKey` se čtou z Blazor konfigurace. Verzované `appsettings*.json` mají hodnoty prázdné; pro lokální vývoj zkopírujte `appsettings.Development.local.example.json` na ignorovaný `appsettings.Development.local.json`. Prázdná konfigurace vede na českou diagnostiku při auth operaci, ne na nekonečný loading. Publishable/anon key je veřejný klientský údaj; oprávnění musí vždy vynucovat RLS. `service_role` a `sb_secret_` validace odmítne.

## Běžný cyklus

```powershell
dotnet restore
npm ci --prefix src/PantryTracker.App
npm run build --prefix src/PantryTracker.App
dotnet build --no-restore
dotnet test --no-build
npm run test:browser --prefix src/PantryTracker.App
```

Playwright vyžaduje jednorázově `npm exec --prefix src/PantryTracker.App playwright install chromium`. IndexedDB se spravuje pouze přes `IOfflineDataStore`; Razor komponenty nesmí přímo volat JS úložiště ani Supabase.

Při změně databáze přidejte novou časově označenou migraci; neměňte již nasazenou migraci. Po funkční změně aktualizujte specifikaci a příslušnou technickou dokumentaci.
