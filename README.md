<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/logo-light.png">
    <img src="docs/logo-dark.png" alt="Filmweb" width="420">
  </picture>
</p>

<p align="center">
  <img alt="Jellyfin 12" src="https://img.shields.io/badge/Jellyfin-12-00a4dc?logo=jellyfin&logoColor=white">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-6b7280"></a>
</p>

<p align="center"><b>Oceny z Filmwebu w Jellyfin: na stronie filmu i serialu, w odtwarzaczu, z linkiem do Filmwebu.</b></p>

> **Fork projektu [Laurels](https://github.com/theqkash/jellyfin-plugin-laurels)** autorstwa [theqkash](https://github.com/theqkash).
> Laurels zbiera oceny z wielu serwisów (IMDb, Rotten Tomatoes, Metacritic, Letterboxd i innych) oraz nagrody filmowe.
> Ta wersja zostawia **wyłącznie Filmweb**: usunięte są pozostałe serwisy z ocenami (MDBList, TMDb), nagrody (Wikidata, biblioteka „Nagrody”) i fragmenty recenzji.
> Wtyczka ma własny GUID, więc można ją zainstalować obok Laurels.

## Co robi

- **Pobiera oceny z Filmwebu** dla filmów i seriali: ocenę użytkowników i ocenę krytyków. Nie wymaga klucza API.
  Tytuły są dopasowywane po tytule oryginalnym *i* roku produkcji. Identyfikator Filmwebu zapisuje się w pozycji; w razie złego dopasowania można go poprawić w edytorze metadanych.
- **Zapisuje ocenę w polach Jellyfin** w skali Filmwebu: 7.2 na Filmwebie to 7.2 przy gwiazdce. Widzą ją wszystkie aplikacje Jellyfin, także telewizory i telefony, i można po niej sortować.
  **Odcinki też**: codzienne zadanie pobiera ocenę każdego odcinka seriali z wybranych bibliotek i zapisuje ją przy gwiazdce odcinka, więc aplikacje na telewizor i telefon pokazują ocenę odcinka z Filmwebu. Pierwsze przejście trwa ok. 1 s na odcinek (zapytania do Filmwebu idą pojedynczo); później pobierane są tylko nowe i nieaktualne. Można to wyłączyć w ustawieniach.
  Ocena krytyków domyślnie nie trafia do pola „ocena krytyków”. Jellyfin trzyma to pole w skali 0–100 i pokazuje jako procent, więc 7.2 zmieniłoby się w 72. Ocenę krytyków widać w skali 0–10 na plakietce. Można ją włączyć w ustawieniach; interfejs w przeglądarce i tak pokaże wtedy 7.2.
- **Strona filmu i serialu** (z wtyczką [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation)): plakietka z logo Filmwebu, oceną, liczbą głosów i oceną krytyków. **Kliknięcie otwiera stronę tytułu na Filmwebie.** Gwiazdka przy ocenie zamienia się w logo Filmwebu, które też jest linkiem. Na stronie odcinka plakietka pokazuje ocenę **tego odcinka** z Filmwebu (dopisek „Odcinek”, link prowadzi do odcinka). Gdy Filmweb nie ma oceny odcinka, oraz na stronie sezonu, pokazuje się ocena serialu z dopiskiem „Serial”.
- **Odtwarzacz**: ocena z Filmwebu pod tytułem w nakładce odtwarzacza. Przy odcinku pokazuje się ocena tego odcinka, a gdy Filmweb jej nie ma, ocena serialu.
- **Ocena krytyków do wyłączenia**: jednym przełącznikiem w ustawieniach. Wtedy nie pokazuje się na plakietce, w odtwarzaczu ani w sekcji ekranu głównego i nie trafia do pól Jellyfin; zostaje tylko ocena użytkowników.
- **Wybór bibliotek**: w ustawieniach zaznaczasz, w których bibliotekach wtyczka działa (domyślnie we wszystkich). W pozostałych nie pobiera ocen i niczego nie pokazuje.
- **Link w zewnętrznych linkach** pozycji: „Filmweb”, obok IMDb i TMDb.
- **Sekcja ekranu głównego** (z wtyczką [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections)): „Najwyżej oceniane na Filmwebie” (co najmniej 500 głosów) i opcjonalnie „Najwyżej oceniane przez krytyków Filmwebu”.

## Wymagania

- Jellyfin 12.0 lub nowszy (wtyczka jest zbudowana na .NET 10).
- Zalecana: wtyczka **File Transformation**. Bez niej oceny nadal trafiają do pól Jellyfin, ale nie ma plakietki, logo ani oceny w odtwarzaczu.
- Opcjonalna: wtyczka **Home Screen Sections**.

Obie wtyczki są w repozytorium `https://www.iamparadox.dev/jellyfin/plugins/manifest.json`.

## Instalacja

1. W Jellyfin otwórz **Panel sterowania > Wtyczki > Repozytoria** i dodaj:

   ```
   https://raw.githubusercontent.com/avcezar/jellyfin-plugin-filmweb/main/manifest.json
   ```

2. W **Katalogu** zainstaluj **Filmweb** i zrestartuj Jellyfin.

Instalacja ręczna: pobierz zip z [Releases](https://github.com/avcezar/jellyfin-plugin-filmweb/releases) i rozpakuj go do `<dane jellyfin>/plugins/Filmweb_<wersja>/`.

## Pierwsze kroki

1. Zainstaluj wtyczkę i zrestartuj Jellyfin.
2. W **Panel sterowania > Wtyczki > Filmweb** wybierz, które oceny Filmwebu trafiają do pól Jellyfin, i co pokazuje interfejs.
3. Nic więcej nie trzeba: po restarcie wtyczka sama od razu pobiera oceny dla tytułów, których jeszcze nie sprawdzała. Przy kolejnych restartach dotyczy to tytułów dodanych w międzyczasie. Potem zadanie **Refresh Filmweb ratings** uruchamia się raz dziennie; można je też uruchomić ręcznie w zaplanowanych zadaniach.
4. Jeśli masz File Transformation, odśwież stronę w przeglądarce.

## Pliki danych

Pobrane oceny trafiają do `<dane jellyfin>/filmweb/ratings/` (filmy i seriale) i `<dane jellyfin>/filmweb/episodes/` (odcinki), po jednym małym pliku JSON na pozycję. Ocenę odcinka pobiera codzienne zadanie, a jeśli jeszcze jej nie ma, także pierwsze wejście na stronę odcinka albo odtwarzanie; odcinek dopasowuje się po numerze sezonu i odcinka. Ponowna instalacja nie pobiera więc wszystkiego od nowa, a wtyczka działa także przy niedostępnym Filmwebie. Oceny są odświeżane domyślnie co 30 dni (można zmienić). Tytuły, których nie udało się pobrać, są ponawiane po 12 godzinach. Zapytania do Filmwebu idą pojedynczo, co najmniej 0,7 s jedno po drugim.

## API

Wszystkie adresy zaczynają się od `/FilmwebRatings`:

| Adres | Dostęp | Do czego |
|---|---|---|
| `GET /FilmwebRatings/Items/{itemId}` | użytkownik | oceny pozycji z pamięci podręcznej |
| `GET /FilmwebRatings/Sections` | użytkownik | sekcje ekranu głównego |
| `POST /FilmwebRatings/Cards` | użytkownik | podpisy kart w sekcjach |
| `POST /FilmwebRatings/Items/{itemId}/Refresh` | administrator | wymuszenie ponownego pobrania |
| `GET /FilmwebRatings/Status` | administrator | stan wtyczki |
| `GET /FilmwebRatings/ClientSettings` | bez logowania | ustawienia potrzebne interfejsowi |

## Budowanie

```
dotnet build Jellyfin.Plugin.Filmweb/Jellyfin.Plugin.Filmweb.csproj -c Release
```

Wymaga .NET SDK 10 lub nowszego. `./build-release.sh [wersja]` buduje zip w formacie katalogu wtyczek i aktualizuje `manifest.json`. Workflow GitHuba robi to samo po wypchnięciu tagu, np. `v0.1.0.0`.

## Podziękowania

Wtyczka powstała na bazie [Laurels](https://github.com/theqkash/jellyfin-plugin-laurels) autorstwa theqkash (licencja MIT). Stamtąd pochodzą klient Filmwebu, dopasowywanie tytułów, pamięć podręczna, integracja z interfejsem i sekcje ekranu głównego.

Filmweb nie ma publicznego API. Wtyczka korzysta z tych samych adresów, których używa strona Filmwebu, a te mogą się zmienić bez uprzedzenia. Projekt nie jest powiązany z Filmwebem. Nazwa i logo Filmweb należą do ich właściciela i służą tu tylko do oznaczenia źródła ocen.

## Licencja

MIT
