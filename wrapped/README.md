# tinymoney Wrapped

Jednorazowe podsumowanie roku w stylu „Spotify Wrapped” dla rodziny. **Nie jest częścią aplikacji** — skrypt tylko czyta bazę (same `SELECT`).

## Uruchomienie (na komputerze z dostępem do bazy)

```bash
cd wrapped
npm install
node wrapped.mjs --secrets /ścieżka/do/appsettings.secret.json --year 2026 \
  --title "Rodzina …" --exclude-categories "Przelewy własne"
```

Zamiast `--secrets` można podać `--conn "Server=…;Database=…;User ID=…;Password=…;"` albo zmienną `TINYMONEY_DB`.

Wynik:
- `out/data.json` — policzone statystyki (warto przejrzeć),
- `out/wrapped.html` — gotowa strona do opublikowania jako artefakt Claude.

Po ręcznej edycji `data.json` (np. pola `texts.intro` / `texts.outro`) wystarczy `node wrapped.mjs --from-json out/data.json`.

## Na co uważać

- `--exclude-categories` / `--exclude-subcategories`: wyklucz przelewy własne, wpłaty na oszczędności itp., inaczej zawyżą wydatki.
- Liczone są tylko transakcje zweryfikowane (`is_verified = 1`).
- Porównanie z poprzednim rokiem obejmuje ten sam okres (do ostatniej transakcji w bieżącym roku).
- Karty bez danych (tagi, budżety, oszczędności, AI) są pomijane automatycznie.
