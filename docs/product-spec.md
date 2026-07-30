# Produktová specifikace

## Cíl

PantryTracker pomáhá členům domácnosti rychle zjistit stav zásob, vyhledat produkt, filtrovat skladová místa a bezpečně přidat či odebrat množství. Primárním zařízením je telefon; desktop nabízí plnohodnotnou navigaci pro správu.

## Role

- `owner` má databázové oprávnění spravovat domácnost, členy a katalog; UI správy členství zatím není dokončené.
- `admin` spravuje katalog, kategorie a skladová místa.
- `member` čte katalog a provádí skladové změny přes RPC.

Autoritu nevynucuje viditelnost odkazu, ale RLS a kontrola v RPC.

## Implementované cesty

- `/`, `/inventory` – přehled, souhrn, skladové a stavové filtry, vyhledávání bez ohledu na českou diakritiku.
- `/products/{id}` – rozdělení stavu a poslední transakce.
- `/login`, `/register`, `/forgot-password`, `/auth/callback` – autentizační tok.
- `/onboarding` – atomické založení domácnosti, Spíže a Sklepa.
- `/scan` – fullscreen scanner EAN/UPC/Code 128, výběr kamery, dostupnost svítilny, ruční vstup a tok známého/neznámého kódu.
- `/shopping` – ruční a produktové položky, návrhy podle minima, dokončení, vrácení a odstranění.
- `/admin` – role-guarded správa produktů, barcode, kategorií, míst a optimalizovaných thumbnails.
- `/offline` – čekající a odmítnuté lokální skladové změny, retry, synchronizace a potvrzené zahození.

## Změna zásoby

Bottom sheet na mobilu a modal na desktopu podporuje přidání/odebrání, skladové místo, desetinné množství, rychlé hodnoty a množství balení z barcode. Každé potvrzení má stabilní `client_operation_id`. Server zamkne zůstatek, nedovolí záporný výsledek, zapíše immutable transakci a při retry vrátí původní výsledek.

Po scan add se dokončí pouze nákupní položka navázaná na stejné `product_id`. Výchozí scanner flow se po zavření změny zásoby obnoví pro rychlé zpracování více položek.

## Nefunkční požadavky

- mobile-first, minimální touch target 44 × 44 px a safe-area spodní navigace;
- sémantické HTML, popisky, focus trap, Escape a návrat focusu;
- krátká 30s cache přehledu bez N+1 dotazů;
- instalovatelný PWA shell, poslední read snapshot a omezená offline fronta změn existujících zásob;
- česká kultura `cs-CZ`.
