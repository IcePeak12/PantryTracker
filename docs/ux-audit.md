# UX a přístupnost – cílený audit

Audit zachovává mobile-first návrh a nemění informační architekturu.

| Nalezený problém | Dopad | Oprava | Ověření |
|---|---|---|---|
| Dialogy neměly společný focus trap, Escape a návrat focusu | Klávesnice a čtečka mohly opustit modal | `DialogFocusManager` a sdílené `openSheet`/`closeSheet`; blokování scrollu | bUnit, Playwright a ruční Tab/Shift+Tab/Escape |
| Focus nebyl vždy zřetelný a animace nerespektovaly preference | Horší ovladatelnost a vestibulární zátěž | globální `:focus-visible`, `prefers-reduced-motion` | kontrola CSS a mobilní smoke |
| Opakované seznamy neměly stabilní klíče | Zbytečné DOM změny a ztráta focusu | `@key` u produktů a nákupních položek | build a komponentové testy |
| Toast mohl po dispose aktualizovat komponentu | Výjimka při rychlé navigaci | zrušitelný timer a dispose guard | build, browser navigace |
| Auth restore byl reentrantní | první načtení končilo stack overflow | guard před synchronní `SessionChanged` událostí | regresní xUnit + Playwright |
| Synchronizační koordinátor mohl doběhnout po dispose | error boundary při redirectu | lifetime token, dispose guard, bezpečný semaphore lifecycle | Playwright chráněné route |
| Offline stav nebyl řešitelný | uživatel neviděl čekající/failed změny | badge, `/offline`, retry, potvrzené discard, čas snapshotu | offline xUnit + ruční scénář |
| PWA update neměl uživatelský tok | stará verze mohla zůstat aktivní | banner, waiting worker, `SKIP_WAITING`, `clients.claim()` | Node PWA test |
| Supabase API hrozilo zařazením do cache | možnost zastaralé auth/datové odpovědi | external a Auth/REST/Storage/Realtime jsou network-only | Node service-worker test |
| Duplicitní Bootstrap obsah ve `wwwroot/lib` se publikoval vedle Tabler bundle | větší PWA artifact | vyloučení `wwwroot/lib/**` z publish content | Release publish a kontrola artifactu |
| Kořen aplikace si po startu ponechal loading kontejner | mobilní horní lišta měla boční okraje a velkou mezeru nad sebou | loading třídy jsou jen ve fallback obsahu, lišta je full-width se safe-area | mobilní smoke |
| Ikona kategorie a skladového místa se zadávala ručně | neplatný nebo neexistující název ikony byl snadný překlep | vizuální výběr všech Tabler Food outline ikon bez variant `-off` | build assetů a mobilní smoke |
| Rozhraní nereagovalo na tmavé systémové téma a mobilní navigace používala textové symboly | horší čitelnost a nekonzistentní ikonografie | systémový dark mode přes `data-bs-theme`, inline Tabler SVG v bottom menu a jednotné mezery ikon v tlačítkách | bUnit + mobilní smoke |
| Přepnutí motivu nebylo pod přímou kontrolou uživatele a uživatelské menu skrývalo identitu | nejasný stav rozhraní a hůře dohledatelné přihlášené konto | přepínač světlého/tmavého režimu s uloženou volbou, plné jméno i e-mail v menu a jednotná ikona lednice v hlavičkách/favicona | build a mobilní smoke |
| Sekce „Více“ byla prostý seznam bez hierarchie | nepůsobila jako součást zbytku rozhraní a rychlé volby nebyly snadno rozlišitelné | přístupné kartové akce se sjednocenými ikonami, popisem a zřetelným cílem | build a mobilní smoke |
| Při přiřazení nového čárového kódu byla nabídka produktů omezena na první výsledky | existující produkt se mohl zdát nedostupný | načtení celého katalogu do selectu a lokální filtrování podle hledaného názvu | build a skenovací smoke |
| Nový produkt vytvořený ze skenu nemohl dostat značku | informace o balení byla neúplná oproti přiřazení k existujícímu produktu | volitelné pole Značka v obou skenovacích formulářích | build a skenovací smoke |
| Po obnovení stránky mohl údaj v uživatelském menu spadnout na obecné „Uživatel“ | přihlášený účet nebyl v hlavičce rozpoznatelný | e-mail se při obnově relace získá z aktuálního auth uživatele, tokenu nebo uložené relace a hlavička reaguje na dokončení relace | build a autentizační testy |
| Prohlížeč mohl upřednostnit původní PNG favicon | v záložce se zobrazovala výchozí ikona místo značky aplikace | pouze verzovaný SVG favicon s ikonou lednice | build a kontrola publikovaného HTML |
| Jméno v mobilní horní liště mohlo vytlačit název a přepínač motivu | ovládací prvky se na úzkém displeji nevešly | kompaktní tlačítko uživatelského menu s identitou až v jeho obsahu | build a mobilní smoke |
| Uvolnění mobilní kamery mohlo vyhodit chybu mimo obsluhu stránky | zavření skeneru nebo ruční zadání kódu skončilo error boundary | zastavení kamery je best-effort a tok skenu bezpečně zpracuje selhání pozastavení | build a mobilní skenovací smoke |
| Filtry míst a sekce administrace byly oddělené řady tlačítek | aktivní obsah neměl jasný vizuální kontext | společná karta se záložkami nahoře a obsahem aktivní sekce uvnitř | bUnit + mobilní smoke |
| Dlouhé názvy, stav, lokace a akce v jednom řádku | nečitelná a překrývající se karta na malém telefonu | víceřádková karta bez truncation, oddělené množství/stav/lokace, popsaná akční tlačítka a stabilní thumbnail | bUnit + mobilní ruční kontrola |

Formátování používá `cs-CZ`, lokální zobrazení času, `0.###` bez zbytečných nul a jednotky `ks`, `kg`, `g`, `l`, `ml`. Databázové timestampy zůstávají UTC. Bundle po minifikaci má přibližně 526 kB CSS a 564 kB JS; AOT nebylo zapnuto bez měření.
