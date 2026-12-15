# Dodatkowe slajdy z ciekawostkami — instrukcja dla agenta

Stałe karty liczy `wrapped.mjs`. Ten plik opisuje, jak dodać slajdy wymyślone na podstawie prawdziwych danych.

## Kroki

1. Uruchom `node wrapped.mjs …` (patrz README). Powstaną `out/data.json` (gotowe statystyki) i `out/transactions.csv` (wszystkie zweryfikowane transakcje z tego i poprzedniego roku: `id,date,amount,isExpense,vendor,cat,sub,description,tags`).
2. Przejrzyj dane skryptem (Python/Node). Szukaj rzeczy zaskakujących, zabawnych albo wzruszających, nie powtarzaj tego, co już jest na stałych kartach.
3. Wybierz **3–6 najlepszych** ciekawostek i zapisz je w `out/extras.json` (format niżej, przykład: `extras.example.json`).
4. `node wrapped.mjs --from-json out/data.json`, obejrzyj wynik (zrzuty ekranu 390×800), opublikuj.

## Zasady

- Każda liczba musi pochodzić z policzenia, nie z szacunku. Policz ją skryptem i sprawdź jeszcze raz przed zapisaniem.
- Pamiętaj o wykluczonych kategoriach (`data.json → excluded`), żeby liczby zgadzały się ze stałymi kartami.
- Po polsku, krótko, ciepło i z humorem. To prezent dla rodziny: bez zawstydzania kogokolwiek i bez moralizowania o wydatkach.
- Ostrożnie z opisami transakcji: mogą zawierać rzeczy prywatne. Cytuj tylko te, które są zabawne i niewinne.
- Lepiej 3 świetne slajdy niż 6 przeciętnych.

## Pomysły, od których można zacząć

- Rytuały: stałe dni tygodnia dla danego miejsca/kategorii (pizza w piątki, zakupy w soboty).
- Serie: najwięcej dni z rzędu w jednym sklepie; najdłuższy okres bez restauracji.
- Sezonowość: co pojawia się tylko latem/zimą; grudniowy skok na prezenty.
- Domowa inflacja: średni paragon w ulubionym sklepie rok do roku.
- Ciche koszty: subskrypcje i stałe opłaty w skali roku, „X zł dziennie”.
- Przeliczniki: ile kaw / tankowań / pizz; co ile dni tankowanie; ile kosztował dzień urlopu (tagi).
- Rekordy: najdroższy tydzień, najtańszy tydzień, najmniejsza transakcja, okrągłe kwoty.
- Pierwszy i ostatni wydatek roku; najdziwniejsza nazwa sklepu.
- Porównania z poprzednim rokiem, których nie ma na karcie „Co się zmieniło”.
- Osobowość roku: zabawny „typ rodziny” wynikający z danych (na koniec, przed podsumowaniem).

## Format `out/extras.json`

Tablica slajdów. Wszystkie pola są opcjonalne, użyj tylko tych, których potrzebujesz:

| pole | znaczenie |
|---|---|
| `id` | nazwa slajdu (dowolna) |
| `after` | id karty, po której wstawić slajd; brak = przed podsumowaniem |
| `kicker` | mały tekst nad tytułem |
| `title` | tytuł |
| `big`, `bigSmall` | wielka liczba / tekst i mniejszy dopisek obok |
| `text`, `after_text` | akapit (lub tablica akapitów) przed i po wykresie/liście |
| `bars` | `[{label, value, display?, note?}]` — poziome paski |
| `cols` | `[{label, value, hi?}]` — słupki pionowe, `hi` wyróżnia |
| `list` | `[{label, value, note?}]` — numerowana lista |
| `note` | drobny przypis na dole |

Id stałych kart (do pola `after`): `intro, count, money, months, categories, vendors-count, vendors-amount, small, biggest, calendar, weekdays, changes, tags, new-vendors, budget, ai, summary`.
