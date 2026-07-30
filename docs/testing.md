# Testování

## Automatické sady

- Node test ověřuje frontend pipeline a absenci CDN.
- xUnit testuje Core pravidla: stavy, české hledání, skladový filtr, souhrn a volbu domácnosti.
- bUnit testuje navigaci podle rolí, mobilní/desktop shell, produktové karty a stock sheet.
- pgTAP v `supabase/tests/database.sql` ověřuje objekty, RLS, role, idempotenci, záporný stav a vazby napříč domácnostmi.

```powershell
npm test --prefix src/PantryTracker.App
dotnet test
supabase test db --workdir supabase
```

Databázové testy vyžadují Supabase CLI a Docker. Pokud nejsou dostupné oba, nesmí být databázová sada reportovaná jako úspěšná.

## Ruční smoke test

1. Přihlásit lokálního uživatele a ověřit automatickou volbu jediné domácnosti.
2. Zúžit přehled na Spíž a vyhledat `cervena`; očekává se Červená čočka.
3. Otevřít plus, uložit změnu a ověřit přehled i historii.
4. Zkusit odebrat více než stav; UI musí zachovat původní hodnotu.
5. Ověřit klávesy Tab/Shift+Tab/Escape a návrat focusu u sheetu.
6. Zkontrolovat mobilní bottom nav a desktop sidebar při breakpointu 992 px.
