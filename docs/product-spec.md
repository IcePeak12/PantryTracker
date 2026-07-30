# Produktová specifikace

## Cíl

PantryTracker pomáhá členům domácnosti rychle zjistit stav zásob, vyhledat produkt, filtrovat skladová místa a bezpečně přidat či odebrat množství. Primárním zařízením je telefon; desktop nabízí plnohodnotnou navigaci pro správu.

## Role

- `owner` spravuje domácnost, členy a katalog.
- `admin` spravuje katalog, kategorie a skladová místa.
- `member` čte katalog a provádí skladové změny přes RPC.

Autoritu nevynucuje viditelnost odkazu, ale RLS a kontrola v RPC.

## Implementované cesty

- `/`, `/inventory` – přehled, souhrn, skladové a stavové filtry, vyhledávání bez ohledu na českou diakritiku.
- `/products/{id}` – rozdělení stavu a poslední transakce.
- `/login`, `/register`, `/forgot-password`, `/auth/callback` – autentizační tok.
- `/onboarding` – atomické založení domácnosti, Spíže a Sklepa.
- `/scan`, `/shopping`, `/admin` – připravené funkční route; reálný skener a katalogová editace nejsou součástí této etapy.

## Změna zásoby

Bottom sheet na mobilu a modal na desktopu podporuje přidání/odebrání, skladové místo, desetinné množství, rychlé hodnoty a množství balení z barcode. Každé potvrzení má stabilní `client_operation_id`. Server zamkne zůstatek, nedovolí záporný výsledek, zapíše immutable transakci a při retry vrátí původní výsledek.

## Nefunkční požadavky

- mobile-first, minimální touch target 44 × 44 px a safe-area spodní navigace;
- sémantické HTML, popisky, focus trap, Escape a návrat focusu;
- krátká 30s cache přehledu bez N+1 dotazů;
- PWA offline shell; změny zásob vyžadují síť;
- česká kultura `cs-CZ`.
