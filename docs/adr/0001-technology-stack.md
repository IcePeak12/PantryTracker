# ADR 0001: Klientská technologická architektura

- Stav: přijato
- Datum: 2026-07-30

## Rozhodnutí

Používáme standalone Blazor WebAssembly PWA, GitHub Pages, Supabase a Tabler. Nevytváříme vlastní serverový ASP.NET Core backend a Supabase SDK skrýváme za adaptéry implementující rozhraní z Core.

## Důvody

**Standalone Blazor WASM** umožňuje sdílet typovaný C# model a validaci s komponentami, běží jako statická aplikace a PWA shell lze instalovat i cacheovat. Cena je větší počáteční download a nemožnost bezpečně držet serverová tajemství.

**GitHub Pages** je jednoduchý, levný a dobře automatizovatelný hosting statického WASM výstupu. Vyžaduje korektní base path a klientský routing fallback; workflow a PWA scope s tím počítají.

**Supabase** dodává PostgreSQL, Auth a Storage bez vlastního serverového provozu. PostgreSQL funkce umožňují atomické a idempotentní změny zásob a RLS drží bezpečnost u dat. Nevýhodou je závislost na jeho API a pečlivější návrh RLS.

**Tabler nad Bootstrapem** nabízí střídmý mobile-first vizuální systém, přístupné HTML stavební prvky a malou integrační režii. Vlastní komponenty zůstávají nativní Razor bez velkého Blazor UI frameworku.

**SDK za adaptérem** brání úniku PostgREST modelů a infrastrukturních detailů do UI, usnadňuje fake testy a případnou výměnu klienta. Razor komponenta pracuje pouze s aplikačními modely a rozhraními.

**Bez vlastního serverového backendu** snižuje počet nasazovaných částí. Autorizaci a atomické operace přebírá PostgreSQL/RLS/RPC. Důsledkem je, že klient nikdy nesmí dostat `service_role` klíč a privilegovaná logika musí zůstat v bezpečných databázových funkcích.
