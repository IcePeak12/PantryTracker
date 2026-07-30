# PantryTracker – pravidla pro změny

Tento soubor přečti před každou změnou v repozitáři.

- Aplikace je navrhovaná mobile-first.
- Razor komponenty nesmí komunikovat přímo se Supabase SDK.
- Přístup k infrastruktuře musí vést přes aplikační rozhraní definovaná v `PantryTracker.Core`.
- Nepoužívej CQRS, MediatR, AutoMapper, generický repository pattern ani zbytečné DDD abstrakce.
- Zdrojový kód čleň vertikálně podle funkcí.
- Každá asynchronní operace podporuje `CancellationToken`, pokud to dává smysl.
- Nepoužívej prázdné `catch` bloky.
- Neukládej do repozitáře klíče ani jiné citlivé údaje.
- Klientská aplikace nikdy nesmí obsahovat Supabase `service_role` klíč.
- Při změně funkcionality aktualizuj odpovídající dokumentaci.
- Před dokončením úkolu vždy spusť build a relevantní testy.
- Neměň nesouvisející části aplikace.
- Všechny npm a NuGet závislosti přesně verzuj.
- Komponenty používají sémantické HTML a přístupné popisky.
