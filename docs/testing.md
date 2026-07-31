# Testování

## Automatické sady

- Node test ověřuje frontend pipeline, absenci CDN, normalizaci a mapování ZXing formátů, PWA manifest, network-only Supabase API a service-worker update.
- xUnit testuje Core pravidla včetně checksumů EAN/UPC, debounce/stop, katalogových guardů, předání thumbnail cesty z karty produktu a prázdné úspěšné RPC odpovědi, návrhů nákupu, realtime lifecycle a offline fronty.
- bUnit testuje navigaci podle rolí, mobilní/desktop shell, produktové karty, stock sheet a scanner přes fake adaptér (ruční vstup, nepodporovaná kamera, stop/dispose).
- pgTAP v `supabase/tests/database.sql` ověřuje objekty, RLS, role, idempotenci, atomický barcode flow, nákupní RPC a vazby napříč domácnostmi.
- Playwright v mobilním viewportu ověřuje login formulář, validační přístupnost, redirect chráněné vnořené route a dostupnost PWA manifestu. Autentizované browser scénáře zatím zůstávají ruční; nejsou vydávány za automaticky pokryté.

```powershell
npm test --prefix src/PantryTracker.App
dotnet test
supabase test db --workdir supabase
npm run test:browser --prefix src/PantryTracker.App
```

Databázové testy vyžadují Supabase CLI a Docker. Pokud nejsou dostupné oba, nesmí být databázová sada reportovaná jako úspěšná.

## Ruční smoke test

1. Přihlásit lokálního uživatele a ověřit automatickou volbu jediné domácnosti.
2. Zúžit přehled na Spíž a vyhledat `cervena`; očekává se Červená čočka.
3. Otevřít plus, uložit změnu a ověřit přehled i historii.
4. Zkusit odebrat více než stav; UI musí zachovat původní hodnotu.
5. Ověřit klávesy Tab/Shift+Tab/Escape a návrat focusu u sheetu.
6. Zkontrolovat mobilní bottom nav a desktop sidebar při breakpointu 992 px.
7. Na telefonu přes HTTPS povolit a zamítnout kameru, přepnout dostupnou kameru/svítilnu a ověřit zhasnutí indikátoru kamery po odchodu.
8. Skenovat známý i neznámý kód, včetně ručního kódu s počáteční nulou; po změně zásoby ověřit obnovení skeneru.
9. Nahrát velkou fotografii produktu v JPEG i mobilním HEIC/HEIF a ověřit čtvercový stabilní thumbnail bez uploadu původního souboru.
10. Na druhém zařízení změnit stejný produkt a ověřit cílený realtime refresh bez dvojího toastu.
11. Na chráněné route provést refresh a ověřit, že zůstane přihlášená; v dialogu zásoby zároveň zkontrolovat okamžitě vyplněné výchozí místo.
12. Otevřít přehled při pomalejším načítání domácnosti a ověřit, že skeleton po dokončení automaticky zmizí bez ručního refresh tlačítka.
13. Na telefonu šířky 320–400 px ověřit produkt s dlouhým názvem a více místy: název, množství, stav i lokace musí být celé čitelné a tlačítka „Odebrat“/„Přidat“ se nesmí překrývat.
14. Přepnout první zařízení offline, přidat a odebrat zásobu, obnovit stránku, zkontrolovat frontu a po připojení její idempotentní odeslání.
