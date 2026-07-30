# Architektura

Závislosti směřují dovnitř:

```text
PantryTracker.App ───────► PantryTracker.Core
       │                         ▲
       └──► PantryTracker.Supabase ┘
```

`Core` nezná Blazor, Supabase SDK ani HTTP. Obsahuje specializovaná rozhraní (`IInventoryQueryService`, `IInventoryCommandService`, `IHouseholdService`) a čistá pravidla. App sestavuje DI, vykresluje Razor komponenty a drží pouze UI stav. Supabase projekt jako jediný referencuje komunitní SDK 1.4.0 a mapuje auth/PostgREST data na aplikační modely.

## Vertikální členění

Každý projekt je členěný podle funkcí Authentication, Households a Inventory. Nepoužívá se CQRS framework, MediatR, AutoMapper ani generický repository. Read model přehledu se načte jediným dotazem přes security-invoker view, má krátkou cache a invaliduje se po změně produktu.

## Autentizace

Supabase adapter ukládá dvojici access/refresh token do izolovaného JS modulu, obnovuje session před vyhodnocením chráněné route a automatické obnovení deleguje SDK. Token se neposílá do logu. REST klient přidává bearer token centralizovaně, bezpečný GET opakuje jednou při přechodné chybě; zápisové RPC automaticky neopakuje.

## Stav aplikace

`AppState` neobsahuje databázovou logiku. Drží aktivní členství, roli, online stav a refresh události. Načítání domácností provádí `HouseholdBootstrapper`. Volba domácnosti a filtr místa se persistují lokálně.

## Databáze

Víceuživatelskou izolaci zajišťuje `household_id`, složené cizí klíče a RLS. Klient nemá DML oprávnění nad balances ani transactions. Jedinou zapisovací cestou je `apply_inventory_change`; onboarding používá `create_household_with_defaults`. Detaily jsou v [database.md](database.md).

Rozhodnutí technologie shrnuje [ADR 0001](adr/0001-technology-stack.md).
