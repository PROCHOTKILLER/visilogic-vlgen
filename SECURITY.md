# Polityka bezpieczeństwa

Nie zgłaszaj podatności przez publiczne issues.

Zgłoszenie podatności wyślij przez kontakt dostępny na profilu właściciela repozytorium lub użyj funkcji **Private vulnerability reporting** GitHub, gdy jest dostępna.

Raport powinien zawierać:

- wersję lub commit,
- kroki odtworzenia,
- wpływ podatności,
- oczekiwane i faktyczne zachowanie,
- dane techniczne lub dowód, bez udostępniania poufnych danych rzeczywistych klientów.

Nie umieszczaj haseł, poufnych plików baz i danych projektów VisiLogic w zgłoszeniu. Możesz udostępnić zanonimizowany, minimalny przykład.

## Model zagrożeń i świadome decyzje

- **Pliki wejściowe są niezaufane.** Archiwa `.vlp`/`.vld` mają limity liczby wpisów i rozmiaru po rozpakowaniu, paczki modeli limit rozmiaru JSON po rozpakowaniu, a pola `file` manifestu odrzucają ścieżki sieciowe (`\\host\udział`, `//host`) i ścieżki urządzeń (`\\?\`, `\\.\`, `CON`, `NUL`, `COM1`…). Pliki robocze zapisu mają losowe nazwy i są tworzone tylko jako nowe.
- **CSV operandów nie jest arkuszem kalkulacyjnym (CWE-1236, decyzja „won't fix”).** Plik z `vlgen operands` jest formatem importu VisiLogic: kolumny, separator i treść opisów muszą zostać takie, jakie VisiLogic zapisuje i wczytuje. Poprzedzanie opisów zaczynających się od `=`, `+`, `-` lub `@` apostrofem albo spacją zmieniłoby opisy operandów po imporcie do sterownika. Nie otwieraj tego pliku w Excelu ani innym arkuszu; do przeglądu użyj edytora tekstu lub `vlgen inspect`.
