# Fortnite PR Tracker — Windows 11 x64

Projekt C#/.NET dla Windows 11. Buduje samodzielny plik EXE (self-contained, single-file).
Program nie otwiera procesu Fortnite, nie czyta jego pamięci, nie wstrzykuje kodu i nie
modyfikuje plików gry. Odczytuje wskazany fragment pulpitu i rozpoznaje tekst przez
wbudowany silnik Windows OCR.

## Budowanie EXE

1. Na Windows 11 x64 zainstaluj **.NET 8 SDK**: https://dotnet.microsoft.com/download/dotnet/8.0
2. Rozpakuj projekt.
3. Uruchom `build_exe.bat`.
4. Gotowy plik pojawi się w katalogu `FortnitePRTracker/bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/`.

Plik jest publikowany jako self-contained single-file, więc nie wymaga osobnej instalacji
Pythona ani .NET Runtime. Do kompilacji potrzebny jest .NET SDK.

## OCR i języki Windows

Aplikacja używa Windows.Media.Ocr. Silnik i pakiety językowe pochodzą z Windows.
Jeżeli OCR nie jest dostępny, doinstaluj w Ustawienia > Czas i język > Język i region
język z funkcją rozpoznawania tekstu (OCR), a następnie uruchom program ponownie.

## Ustawienie obszaru

Edytuj `config.json` obok EXE:
- `CaptureRegion.Left`, `Top`, `Width`, `Height` — obszar pulpitu w pikselach.
- `PollIntervalMs` — interwał odczytu.
- `EventRegex` — wzorzec komunikatu; grupa przechwytująca jest nickiem.
- `NotificationSeconds` — czas powiadomienia.
Położenie zależy od rozdzielczości, skalowania i monitora. Ustaw grę w oknie bez ramek
i dopasuj region do komunikatu eliminacji. Domyślna reguła rozpoznaje tekst podobny do
„ELIMINATED Nickname”; nie gwarantuje wykrycia komunikatów, które nie zawierają tego słowa.

## Power Ranking

Nie ma jednego uniwersalnego, gwarantowanego publicznego API PR. Trackery mogą wymagać
klucza, ograniczać zapytania, zmieniać API lub nie udostępniać statystyk. Używaj źródła
zgodnie z jego regulaminem.

Przykład: endpoint zwraca `{"player":{"pr":1234}}`:
- `PrUrlTemplate`: `https://twoj-endpoint.example/api/player?name={nickname}`
- `PrJsonPath`: `player.pr`
- `ApiKeyHeader`: np. `Authorization`
- `ApiKeyValue`: klucz API

## Ograniczenia i bezpieczeństwo

OCR jest podatny na błędy odczytu, animacje i nakładające się elementy HUD. Program nie
gwarantuje zgodności z politykami Epic/antycheat; sprawdź aktualne zasady gry przed
użyciem. Działa zewnętrznie i nie ingeruje w pamięć procesu ani pliki gry.
