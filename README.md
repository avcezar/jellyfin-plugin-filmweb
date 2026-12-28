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

<p align="center"><b>Oceny z Filmwebu w Jellyfin.</b></p>

<p align="center"><img src="img/look/detail-page.png" alt="Strona filmu w Jellyfin z plakietką oceny z Filmwebu" width="100%"></p>
<p align="center"><sub>Na zrzucie użyty motyw <a href="https://github.com/mihaif7/elegantfin-jf12">elegantfin-jf12</a>.</sub></p>

> Fork wtyczki [Laurels](https://github.com/theqkash/jellyfin-plugin-laurels) autorstwa theqkash, ograniczony do samego Filmwebu (bez innych serwisów z ocenami i bez nagród).

## Spis treści

- [Co robi](#co-robi)
- [Wymagania](#wymagania)
- [Instalacja](#instalacja)
- [Uwagi](#uwagi)
- [Licencja](#licencja)

## Co robi

- Pobiera oceny z Filmwebu dla filmów, seriali i odcinków (bez klucza API) i zapisuje je przy gwiazdce w Jellyfin.
- Na stronie filmu, serialu i odcinka pokazuje plakietkę z logo Filmwebu i oceną. Kliknięcie otwiera tytuł na Filmwebie.
- Pokazuje ocenę w odtwarzaczu.
- Dodaje sekcję „Najwyżej oceniane na Filmwebie” na ekranie głównym.
- W ustawieniach: wybór bibliotek, ocena krytyków (włączona lub wyłączona), oceny odcinków.

## Wymagania

- Jellyfin 12 lub nowszy.
- [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation): potrzebna do plakietki i oceny w odtwarzaczu.
- [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections) (opcjonalnie): potrzebna do sekcji na ekranie głównym.

Obie wtyczki są w repozytorium `https://www.iamparadox.dev/jellyfin/plugins/manifest.json`.

## Instalacja

1. **Panel sterowania > Wtyczki > Repozytoria**, dodaj:

   ```
   https://raw.githubusercontent.com/avcezar/jellyfin-plugin-filmweb/main/manifest.json
   ```

2. Zainstaluj **Filmweb** z Katalogu i zrestartuj Jellyfin.

Po restarcie wtyczka sama zaczyna pobierać oceny, a potem odświeża je raz dziennie. Ustawienia: **Filmweb** w menu panelu sterowania.

## Uwagi

Filmweb nie ma publicznego API. Wtyczka korzysta z adresów, których używa strona Filmwebu, a te mogą się zmienić bez uprzedzenia. Projekt nie jest powiązany z Filmwebem.

## Licencja

MIT. Oparte na [Laurels](https://github.com/theqkash/jellyfin-plugin-laurels) (theqkash).
