# Architektura

Závislosti směřují dovnitř:

```text
PantryTracker.App ───────► PantryTracker.Core
       │                         ▲
       └──► PantryTracker.Supabase ┘
```

`Core` nezná Blazor, Supabase SDK ani HTTP. Obsahuje specializovaná rozhraní (`IInventoryQueryService`, `IBarcodeScanner`, `IBarcodeLookupService`, `ICatalogAdministrationService`, `IProductThumbnailService`, `IShoppingListService`, `IHouseholdRealtimeService`, `IOfflineDataStore`) a čistá pravidla. App sestavuje DI, vykresluje Razor komponenty a drží pouze UI stav. Supabase projekt jako jediný referencuje komunitní SDK 1.4.0 a mapuje auth/PostgREST/Realtime/Storage data na aplikační modely.

## Vertikální členění

Každý projekt je členěný podle funkcí Authentication, Households, Inventory, Barcodes, Catalog, Thumbnails a Shopping. Nepoužívá se CQRS framework, MediatR, AutoMapper ani generický repository. Read model přehledu se načte jediným dotazem přes security-invoker view, má krátkou cache a invaliduje se po změně produktu; vytvoření produktu ve skeneru také ihned vyvolá obnovení přehledu.

## Browser interop

ZXing a práce s canvasem jsou izolované v ES modulech. Razor stránka používá mockovatelné `IBarcodeScanner`; adaptér vlastní `DotNetObjectReference`, decode loop i media tracky a při stop/dispose je uvolní. Podporované hints omezují dekódování na EAN-13, EAN-8, UPC-A, UPC-E a Code 128. Zpracování thumbnails přijímá také mobilní HEIC/HEIF, používá `createImageBitmap` s HTML image fallbackem, před uploadem obrázek ořízne na čtverec, zmenší jej na 256 px a exportuje WebP s JPEG fallbackem. Pokud produkt fotku nemá, read model předá ikonu a barvu kategorie a karta je použije jako vizuální fallback.

## Autentizace

Supabase adapter ukládá dvojici access/refresh token do izolovaného JS modulu, obnovuje session před vyhodnocením chráněné route a automatické obnovení deleguje SDK. Provider vytvoří sdílený completion handle ještě před spuštěním obnovy a všechny souběžné i synchronně vyvolané dotazy na stav čekají na tentýž pokus, takže refresh chráněné route nevytvoří přechodný anonymní stav. Token se neposílá do logu. REST klient přidává bearer token centralizovaně, bezpečný GET opakuje jednou při přechodné chybě a úspěšné void RPC přijímá i jako `204` nebo prázdné tělo; zápisové RPC automaticky neopakuje. Výjimkou je `apply_inventory_change`, které klient při nedoručeném potvrzení jednou zopakuje se stejným `client_operation_id`; databázová funkce tak druhý požadavek bezpečně jen potvrdí.

## Stav aplikace

`AppState` neobsahuje databázovou logiku. Drží aktivní členství, roli, online stav a refresh události. Načítání domácností provádí `HouseholdBootstrapper`; inventář po dokončení souběžného bootstrapu automaticky naváže načtením aktivní domácnosti a při jejím přepnutí zahodí zastaralý request. Volba domácnosti a filtr místa se persistují lokálně. Scanner vždy pozastaví decode před lookupem nebo dialogem; skladová RPC zůstává jedinou autoritou pro výsledné množství.

## Realtime a offline

Jediná scoped `HouseholdRealtimeService` spravuje jeden channel aktivní domácnosti, debounce 250 ms, cílenou invalidaci produktu, oddělený refresh nákupu a exponenciální reconnect 1–30 s. Změna domácnosti, logout i dispose předchozí subscription zruší. Selhání realtime neblokuje REST ani ruční refresh.

IndexedDB drží poslední úspěšný household snapshot a perzistentní frontu skladových změn. Offline lze měnit jen existující produkt a známý barcode; neznámý barcode, katalog, membership a thumbnail zůstávají online-only. Fronta zachová původní `client_operation_id`, odesílá sekvenčně, idempotentní odpověď považuje za úspěch a doménový konflikt označí jako řešitelnou chybu bez blokování dalších položek.

## Databáze

Víceuživatelskou izolaci zajišťuje `household_id`, složené cizí klíče a RLS. Klient nemá DML oprávnění nad balances ani transactions. `apply_inventory_change` je jediná cesta ke změně zásoby; specializovaná RPC atomicky spravují neznámé kódy, administraci a nákupní seznam. Privátní Storage bucket ověřuje household z prvního segmentu cesty. Detaily jsou v [database.md](database.md).

Rozhodnutí technologie shrnuje [ADR 0001](adr/0001-technology-stack.md).
