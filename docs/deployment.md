# Nasazení na GitHub Pages

Workflow `.github/workflows/deploy-pages.yml` sestaví assety a Release publish standalone Blazor WASM. Před uploadem upraví `<base href>` na název repozitáře a vygeneruje produkční konfiguraci z GitHub repository variables:

- `SUPABASE_URL`
- `SUPABASE_PUBLISHABLE_KEY`

Publishable key není autorizační tajemství, přesto se nesmí zaměnit za `service_role`. Produkční Supabase musí povolit výslednou Pages URL v Auth redirect URLs.

V GitHub nastavení zvolte Pages source „GitHub Actions“. Push do `main` spustí build, testy a deploy. PWA service worker používá registrační scope, takže funguje i v podadresáři repozitáře.

Lokální Release kontrola:

```powershell
npm ci --prefix src/PantryTracker.App
npm run build --prefix src/PantryTracker.App
dotnet publish src/PantryTracker.App/PantryTracker.App.csproj -c Release -o artifacts/publish
```
