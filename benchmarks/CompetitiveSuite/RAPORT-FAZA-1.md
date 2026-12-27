# DRNumber.NET · faza 1

**Rekomenduję beta.4 poświęconą wydajności.** Najmocniejszym wynikiem DR64 jest dokładne sumowanie niewielkich ułamków z powtarzalnymi mianownikami przy małej alokacji. Największy koszt ujawnia się, gdy końcowy ułamek wypada poza pola formatu. Wtedy wybór BestFraction może zdominować całą sumę. Zmiana domyślnej polityki zmieniłaby kontrakt. W tej fazie nie zmieniałem biblioteki.

[Dashboard EN](DRNumber-benchmark.en.html) · [Oryginał PL](DRNumber-benchmark.html) · [Metoda i odtworzenie](v2/README.md) · [Środowisko](v2/evidence/host.txt) · [Dane](v2/evidence/)

## 1. Które źródła mieszczą się dokładnie?

Odsetek dokładnych lewych operandów w procentach. Oba zbiory połączono wewnątrz każdej grupy. Losowanie ze zwracaniem, 12 celowo różnych rozkładów. Proporcje w tej próbie nie opisują rynku. Ułamki arbitralnej precyzji są odniesieniem przy dostatecznych zasobach. Kolumny IEEE i decimal opisują pojemność formatów, a dla DR potwierdzono ją także pomiarem .NET.

| Źródła | Pary | float | double | decimal | DR64 | DR128 | binary128 |
|---|---:|---:|---:|---:|---:|---:|---:|
| Małe całkowite | 50 000 | 100 | 100 | 100 | 100 | 100 | 100 |
| Duże całkowite | 50 000 | 0 | 0 | 100 | 0 | 100 | 100 |
| Dziesiętne, skala 1–6 | 100 000 | 1,339 | 4,157 | 100 | 61,336 | 100 | 4,157 |
| Dziesiętne, skala 10–28 | 100 000 | 0 | 0 | 100 | 0 | 0 | 0 |
| Małe ułamki | 100 000 | 0,389 | 0,389 | 0,992 | 100 | 100 | 0,389 |
| Duże ułamki | 100 000 | 0 | 0 | 0 | 10,672 | 69,543 | 0 |
| Skalowane ułamki | 100 000 | 0,514 | 2,331 | 0,465 | 10,935 | 93,939 | 2,331 |
| Normalne binary64 | 100 000 | 0 | 100 | 3,137 | 50,208 | 100 | 100 |
| 113 bitów | 100 000 | 0 | 0 | 0 | 0 | 50,211 | 100 |
| Szerokie wykładniki | 100 000 | 0,724 | 5,703 | 0,301 | 5,7 | 91,259 | 91,265 |
| Okolice połowy ULP | 50 000 | 0 | 26,74 | 14,576 | 20,03 | 60,022 | 66,554 |
| Mieszane źródła | 50 000 | 9,27 | 21,396 | 37,922 | 32,494 | 78,484 | 51,212 |

## 2. Kiedy oba wejścia i wynik są dokładne?

Każda komórka podaje procent wszystkich par danej grupy dla **+, −, ×, ÷** w tej kolejności. [Pełna tabela](summary.csv) oddziela dopasowanie wyniku, operandów i ich części wspólnej. [Rzeczywiste wyniki](v2/evidence/measured.csv) uwzględniają także przypadki trafienia w dokładny wynik po zaokrągleniu wejść.

| Grupa | DR64 | DR128 |
|---|---|---|
| Małe ułamki | 100 / 100 / 100 / 100 | 100 / 100 / 100 / 100 |
| Duże ułamki | 0 / 0 / 0 / 0 | 3,61 / 3,576 / 4,042 / 4,083 |
| Skalowane ułamki | 0,191 / 0,19 / 0,594 / 0,531 | 6,657 / 6,664 / 65,636 / 65,705 |
| Skala dziesiętna 1–6 | 7,731 / 7,897 / 0,327 / 13,091 | 100 / 100 / 92,681 / 100 |
| Normalne binary64 | 0,033 / 0,03 / 0 / 0 | 5,961 / 5,961 / 100 / 44,533 |
| Mieszane źródła | 3,256 / 3,292 / 3,518 / 4,102 | 14,744 / 14,754 / 28,858 / 20,828 |

Dla małych ułamków double i binary128 osiągnęły po 0,001% dla trzech pierwszych działań i 0% dla dzielenia. Decimal osiągnął odpowiednio 0,011% i 0,002%. Dla skali dziesiętnej 1–6 decimal zachował oba wejścia i dokładne wyniki pierwszych trzech działań w 100% prób, ilorazu w 0%. Zero opisuje tę próbę.

## 3. Polityki zaokrąglania

Sprawdzono milion par, oba wejścia oraz cztery działania w dwóch szerokościach i przy obu politykach. To 24 mln obserwacji, w tym 16 mln wyników działań lub statusów. Wszystkie przypadki z gwarancją dokładności przeszły. Wszystkie wyniki i statusy Binary zgodziły się z modelem. Do niezależnej wyroczni Stern–Brocota z projektu skierowałem pary o indeksach 0, 250, 500 i tak dalej w każdej części. Sprawdzono 45 930 skończonych odpowiedzi BestFraction, bez rozbieżności. To próba optymalności na 4 000 parach. Każdy skończony wynik obu polityk porównano z dokładnym celem źródłowym. Dla całego zbioru sprawdziłem również, czy lokalny błąd BestFraction nie przekracza błędu dopuszczalnego kandydata Binary na tych samych zapisanych operandach. Gdy w zasięgu tego błędu nie było żadnej niezerowej wartości trybu wymiernego, wymagałem zgodności z Binary.

| Szerokość | Oba wejścia i wynik dokładne | Wynik dokładny Binary | Wynik dokładny BestFraction | Best bliżej | Best dalej | Taki sam błąd | Brak dwóch skończonych wyników |
|---|---:|---:|---:|---:|---:|---:|---:|
| DR64 | 645 704 | 647 162 | 660 481 | 1 009 027 | 119 249 | 2 493 138 | 378 586 |
| DR128 | 1 586 673 | 1 586 996 | 1 592 771 | 1 246 502 | 74 730 | 2 616 450 | 62 318 |

To kontrolne liczebności na 4 mln działań na szerokość. Obie polityki zachowują dokładne wartości w obu trybach. Przy braku dokładnej reprezentacji Binary wybiera najbliższą binarną, BestFraction szuka też ułamków. Każda polityka zaokrągla własne wejścia. Dla źródłowego ilorazu dwóch dużych ułamków DR64 BestFraction był bliżej w 81 176 ze 100 000 prób, dalej w 8 537. Zmiana błędu wejść może znieść wcześniejszą kompensację. Nie jest to dowód błędu lokalnego zaokrąglenia.

Dla DR64 przepełnienie wejścia wykluczyło 305 044 działań, wyniku 46 621, zerowy dzielnik po zaokrągleniu 26 921. Dla DR128 odpowiednio 37 108, 21 027 i 4 183. Obie polityki dały tu takie same liczebności. Utrata wartości niezerowej do zera jest osobną cechą skończonego wyniku. Tolerancja |błąd| / max(1, |cel|) ≤ 10⁻¹² może ukryć tę utratę.

## 4–5. Koszt operatorów i pamięć

Ryzen 7 9800X3D, Linux x64, SDK 10.0.405, .NET 10.0.16, Release, CPU 3, kompilacja warstwowa wyłączona. Poniżej mediany **ns/op** dla 256 niezależnych wyników na wywołanie. Wejścia operatorów przygotowano wcześniej. Create obejmuje utworzenie z dwóch składników Int32. Kolumna B/op pokazuje alokacje zarządzane w kolejności +, −, ×, ÷. Jedna liczba oznacza identyczny wynik dla wszystkich czterech działań.

| Grupa i metoda | Create | + | − | × | ÷ | B/op |
|---|---:|---:|---:|---:|---:|---|
| Small DR64 BestFraction | 10,04 | 22,54 | 23,15 | 18,51 | 17,36 | 0 |
| Small DR64 Binary | 10,04 | 22,51 | 23,16 | 18,58 | 17,37 | 0 |
| Small DR128 BestFraction | 14,38 | 51,93 | 52,57 | 22,31 | 21,81 | 0 |
| Small DR128 Binary | 14,39 | 51,86 | 52,56 | 22,32 | 21,82 | 0 |
| Small Rationals | 4,25 | 22,96 | 22,69 | 16,43 | 16,25 | 0 |
| Small ERational | 38,20 | 120,39 | 119,05 | 75,53 | 79,77 | 788,88 / 819,75 / 533,88 / 553,38 |
| Small double | 0,77 | 0,42 | 0,33 | 0,42 | 0,77 | 0 |
| Small decimal | 39,88 | 6,78 | 6,96 | 28,47 | 54,13 | 0 |
| Large DR64 BestFraction | 14,91 | 281,68 | 284,77 | 315,22 | 312,71 | 0 |
| Large DR64 Binary | 14,91 | 43,22 | 43,88 | 71,37 | 68,17 | 0 |
| Large DR128 BestFraction | 16,39 | 63,59 | 64,05 | 31,46 | 30,32 | 0 |
| Large Rationals | 4,08 | 66,60 | 63,12 | 28,18 | 29,29 | 128 / 128 / 64 / 64 |
| Large ERational | 37,95 | 139,76 | 146,46 | 93,20 | 91,99 | 796,25 / 827,88 / 538,25 / 557,75 |

Small ma składniki do 10 000. Dla każdego operatora DR64, DR128 i obie biblioteki wymierne zwróciły 256/256 dokładnych wyników. Double i decimal uzyskały po 0/256 względem ułamków źródłowych. W Large składniki mają do 27 bitów. Wszystkie wejścia DR64 były dokładne, ale dla każdego działania obie polityki osiągnęły 0/256 dokładnych odpowiedzi. DR128, Rationals i ERational zachowały 256/256. Grupy skalarne różnią się od szerszego spisu matematycznego.

[320 komórek](v2/evidence/scalar.csv) zawiera dla każdej średnią, medianę, odchylenie standardowe, MAD, przedział dla średniej, przepustowość, obie miary alokacji, trzy średnie procesów i [kontrolę wyników](v2/evidence/check.csv). DR64 BestFraction przy Small + uzyskał średnio 22,537 ns/op, SD 0,014, MAD 0,010, przybliżony przedział 95% 22,516–22,557 i 44,37 mln op/s. W Shared ÷ mediana 13,91 ns/op współistnieje z przedziałem 6,98–24,98. Trzeci proces był wolniejszy. Nie usunąłem odstających obserwacji.

Na komórkę przypada 36 średnich z iteracji w trzech procesach. Przedziały t-Studenta wykorzystują trzy średnie procesów. Rozdzielczość jest ograniczona przy tak małej liczbie powtórzeń. Z powodu błędu budowy pomocniczego projektu BDN użyłem InProcessEmit w oddzielnym procesie dla każdej grupy i powtórzenia. Zachowałem 5 rozgrzewek i 12 iteracji, skróciłem cel z 150 do 12 ms. To pomiar eksploracyjny na jednym hoście. P95 danych historycznych opisuje średnie przedziałów, bez wnioskowania o ogonie opóźnień pojedynczego działania.

### Sprawiedliwość pomiaru i rozszerzenia

Losowane tablice z tym samym ziarnem powstają w Setup. Wyniki trafiają do rozłącznego segmentu zwracanej tablicy, więc każda operacja ma obserwowalny zapis. Ten sam generyczny szkielet korzysta ze statycznych metod interfejsu. Operacja jest wybierana przed pętlą. Nie ma konwersji wartości do object w mierzonej pętli. Odczyt i zapis różnych rozmiarów oraz wywołania dla typu referencyjnego nadal kosztują różnie. Rationals i ERational zwracają zwykły wynik API bez wymuszenia skrócenia. Do tabeli przyjąłem alokacje bieżącego wątku z ośmiu dodatkowych wywołań po rozgrzaniu. Wyniki MemoryDiagnoser różniły się o najwyżej 0,5 B/op. W 12 z 320 komórek odchylenie standardowe przekraczało 10% średniej.

[106 dodatkowych komórek](v2/evidence/extended.csv) rozdziela przepustowość wektorów, zależne łańcuchy i API. W łańcuchu każde kolejne wejście zależy od poprzedniego wyniku. Te same dokładne stany pośrednie sprawdzono po każdym z 256 kroków. Dla dodawania DR64 zmierzono 8,22 ns/krok, DR128 24,24. To koszt sekwencji z zapisem i sterowaniem pętli. Nie należy odejmować go od innej próby na osobnym rozkładzie.

Na wspólnej siatce dwójkowej dodawanie kosztowało 8,57 ns/op dla DR64, 20,96 dla DR128, 19,15 dla GMP, 8,73 dla binary128, 5,20 dla MPFR przy 113 bitach, 71,44 dla ułamka BigInteger, 179,10 dla EFloat i 101,96 dla EDecimal. Natywne wywołania obejmują całe bloki, część metod zarządzanych używa delegatów. MPFR ma własny zakres wykładnika. Wyniki dotyczą tylko tej dokładnej siatki.

Panel zawiera też float, Generic Math, porównania, równość, CompareTo, resztę, konwersje w obie strony dla Int64, Int128, double i decimal, tekst, UTF-8, JSON i zapis binarny. Int128 sprawdzano na liczbach przesuniętych o 66 bitów, bez pełnego przeglądu gęstych 128-bitowych źródeł. Test API obejmuje delegat i zapis. Dla DR64 sama pętla kontrolna kosztowała 1,57 ns/op wobec 1,73 ns dla zapisu binarnego.

## 6–8. Kiedy wybrać który typ?

- **DR64** pasuje do małych ułamków i sum z niewielką liczbą mianowników. Przy wspólnym mianowniku 1009 dodawanie BestFraction kosztowało 13,40 ns wobec 22,96 dla Rationals.
- **DR128** ma przewagę nad DR64, gdy wyniki jednego działania przekraczają 28 bitów pól ułamkowych, ale mieszczą się w 58. To widać w Large. Przy dużych przesunięciach istotna jest także ochrona wejść przed zaokrągleniem.
- **Rationals** tanio tworzy wartości, zachowuje wielkie dokładne wyniki i wyprzedza DR64 przy zmiennych mianownikach. **ERational** oferuje dokładny wynik i niższy koszt od DR64 BestFraction we wszystkich czterech działaniach Large, płacąc za to alokacjami. Przewaga zależy od sposobu normalizacji.
- **double** jest szczególnie korzystny przy źródłach binary64 i wymaganiu przepustowości. **decimal** dokładnie przechowuje wszystkie wylosowane dziesiętne o skali do 28 i szybko je dodaje. Dokładność dalszego obliczenia zależy od skali i zakresu. **GMP** zwraca dokładne sumy zmiennych ułamków znacznie szybciej od DR64. Jego pamięć natywna nie wchodzi do B/op .NET.

## Weryfikacja historycznych problemów A–F

Odtworzyłem oryginalny mechanizm na CPU 6 z limitem sterty 256 MiB, po trzy osobne procesy na przypadek i ustawienie, po 20 przedziałów. [Pomiary kontrolne](v2/evidence/control.csv) różnią się flagą DOTNET_TieredCompilation. Flaga 1 włącza kompilację warstwową, bez gwarancji konkretnego poziomu JIT podczas pomiaru. Wszystkie liczby w tabeli to mediany µs/zadanie. A–D obejmują tworzenie wejść. E obejmuje samo kodowanie. F podano w tych samych jednostkach.

| Przypadek | beta.3 DR64 lub F | Teraz 1 | Teraz 0 | Porównanie przy 1 |
|---|---:|---:|---:|---|
| A · zmienne 16 | 92,28 | 93,99 | 61,07 | DR128 23,14 · Rationals 3,94 · GMP 1,76 |
| B · zmienne 64 | 162,11 | 162,71 | 81,57 | DR128 82,82 · Rationals 15,81 · GMP 7,47 |
| C · mixed-64 | 10,04 | 10,03 | 1,65 | Rationals 10,29 · GMP 6,05 |
| D · repeated-64 | 13,46 | 13,62 | 2,17 | Rationals 12,83 · GMP 6,19 |
| E · kowariancja | 111,04 | 111,06 | 91,43 | DR128 0,138 |
| F · ERational mixed-64 | 60 626,75 | 61 781,60 | 22 771,45 | DR64 10,03 · Rationals 10,29 |

Różnica między ustawieniami jest duża nawet dla tego samego kodu i danych. Przy D odwraca kolejność DR64 i Rationals. Krótki test uruchomienia nie wystarcza do prognozowania całodziennej pracy procesu.

### Skąd bierze się koszt

[182 pomiary częściowe](v2/evidence/phases.csv) wykonano oddzielnie na CPU 3 z wyłączoną kompilacją warstwową. Poniżej mediany µs na zadanie DR64. Każda kolumna pochodzi z osobnej próby. Fazy częściowo się pokrywają. Nie sumować.

| Dane | Utworzenie | Akumulacja | Redukcja i eksport stanu | Binary | BestFraction | Generowanie kandydatów | Eksport DR64 |
|---|---:|---:|---:|---:|---:|---:|---:|
| A | 0,160 | 1,892 | 0,440 | 0,849 | 58,160 | 39,331 | 0,084 |
| B | 0,567 | 10,482 | 1,319 | 1,702 | 70,383 | 46,751 | 0,094 |
| C | 0,447 | 1,135 | 0,055 | 0,020 | 0,020 | — | 0,083 |
| D | 0,544 | 1,535 | 0,026 | 0,020 | 0,020 | — | 0,058 |
| E | 79,022 | 46,394 | 16,412 + 25,447 | 4,520 | 93,388 | 57,636 | 0,161 |

**A i B.** Skrócone ułamki mają po 145/148 i 450/457 bitów licznika/mianownika. [Ślad diagnostyczny](v2/evidence/trace.txt) potwierdza przejście obu szerokości do BigInteger. DR64 przeszukuje 56 i 54 wykładniki, DR128 sprawdza okno dwóch wykładników. Samo wywołanie kodera BigInteger po redukcji dla DR64 kosztowało 57,775 i 69,202 µs przy BestFraction, a 0,496 i 0,514 µs przy Binary. Wyszukiwanie sąsiadów zmierzono osobno przez wywołanie pomocniczej metody na tych samych wykładnikach, z pominięciem oceny i pakowania. Obie sumy wymagają przybliżenia w obu formatach DR.

**C i D.** Stany pozostały wąskie. Wyniki mają 11/16 i 12/12 bitów. Ścieżka wyszukiwania nie była potrzebna, stąd kreska. Wymuszone wejście do kodera BigInteger kosztowało 0,357 i 0,266 µs dla BestFraction. To kontrola poza zwykłą ścieżką. Pełne zadania DR64 przydzieliły po 600 B, w tym 536 B tablicy wejść. Rationals przydzielił 7 128 i 9 760 B.

**E.** Przy przesunięciach 4 i 5 miliardów żadne z 64 źródeł nie weszło do DR64 dokładnie. Wynik obliczony na zapisanych wartościach ma 1250/1259 bitów. Obie polityki zwróciły słowo 1FB03CF7B477AD10, mimo sprawdzenia 52 wykładników przez BestFraction. Sam koder BestFraction przydzielił 219 712 B. Próba częściowa używa alternatywnej akumulacji ExactMoments. Osobno zmierzono migawkę oraz obliczenie kowariancji z sum. Produkcyjne PopulationCovariance z przygotowanymi danymi kosztowało 131,28 µs. Kontrola Encode128 używa własnych wejść DR128. Wiersz DR128.best w diagnostyce koduje trudniejszy ułamek uzyskany z wejść DR64. To różne cele.

**F.** W ERational nieskrócony mianownik ma 576 bitów, po redukcji 16. Utworzenie danych kosztowało 1,73 µs, dodawanie z testem wspólnego mianownika 9,17 µs, zwykłe Add 8,42 µs. Samo ToLowestTerms kosztowało 23,12 **ms** i 67 101 384 B. Sam NWD EInteger odtworzył ten koszt przy 22,97 ms i 67 100 912 B. Redukcja po każdym dodaniu dała ten sam wynik w 13,53 µs i 75 096 B z przygotowanych wejść, co osiem w 19,66 µs i 90 496 B. Dla B redukcja w każdym kroku kosztowała aż 1 378,70 µs. Przyczyną jest współdziałanie odroczonej redukcji, konkretnej pary wielkich liczb i implementacji NWD w PeterO.Numbers 1.8.2. Nie ma podstaw do przypisywania 60 ms każdej operacji ERational.

## 9–12. Decyzja o beta.4 i kolejne badania

Kolejność prac, którą proponuję przed 1.0, wynika z kosztu mierzonego na tym hoście i liczby scenariuszy, których dotyczy problem.

1. **Kodowanie DR64 BestFraction po przejściu do BigInteger.** Sprawdzić, czy da się bezpiecznie ograniczyć zbiór wykładników także dla DR64. Wymaga to osobnego dowodu dla granic i remisów oraz regresji słów wyjściowych. Największy koszt obejmuje wyszukiwanie i ocenę kandydatów w A, B i E.
2. **Operatory DR64 dla niedokładnych wyników małych pól.** W Large pojedyncza operacja BestFraction kosztuje około 282–315 ns. Tu nie ma alokacji, więc warto profilować dzielenia całkowite i liczbę kandydatów na ścieżce stałej szerokości. Nie przenosić automatycznie diagnozy z akumulatora BigInteger.
3. **Reszta i przejścia przez ułamki wielkiej precyzji.** Dla kontrolowanych danych % w DR64 kosztował 377,76 ns i 192,875 B/op wobec 31,58 ns i 0 B/op w DR128. Sprawdzić udział AsFraction, redukcji oraz ponownego kodowania. Powtórzyć na niedwójkowych dzielnikach i przy różnym rozmiarze ilorazu.

**Tak dla beta.4 jako etapu prac.** Warto ustalić osobne kryteria akceptacji dla wyników dokładnych i przybliżonych oraz dla krótkich i rozgrzanych procesów. Te dane nie uzasadniają jeszcze publikacji ani obietnic dotyczących przyspieszenia.

**Najlepszy zaobserwowany kompromis** to mixed-64. DR64 zachował 64/64 wejść oraz dokładną sumę −1329/64576 przy 600 B. W teście kontrolnym z włączoną kompilacją warstwową czas był zbliżony do Rationals przy prawie 12 razy mniejszej alokacji zarządzanej. Double zachował 35/64 źródeł i przeszedł tolerancję bez zachowania dokładnego wyniku. To rzeczywiście zmierzony przykład syntetyczny. Nie badano danych klientów.

Następne pomiary powinny objąć rozliczanie proporcjonalne z regułami walutowymi, znaczniki czasu i resampling, konwersje jednostek, iloczyny skalarne oraz kowariancję z dużym przesunięciem. Zmieniać długość serii i liczbę unikatowych mianowników niezależnie. Mierzyć błąd względem źródła i zapisanych danych, koszt pełnego importu i eksportu, maksymalny rozmiar stanu, RSS, pamięć natywną i pracę GC. Powtórzyć na drugim hoście, z dłuższymi iteracjami, inną architekturą i nowym zbiorem weryfikacyjnym.

## Audyt matematyczny i ograniczenia

- Dla skróconego x = a/b · 2ᵏ, a i b nieparzystych, dopuszczalne j leżą od k − (m − bitlen(a)) do k + (m − bitlen(b)). Oba pola muszą się mieścić i przedział musi przecinać zakres skali. [Specyfikacja](../../docs/FORMAT.md) daje m = 28, j od −32 do 31 oraz m = 58, j od −512 do 511. Dla b = 1 dochodzi możliwość binarna. Precyzje DR to 52 i 112, najmniejsze wykładniki jednostek −1073 i −16493.
- Dla IEEE binary32/64/128 wymagana jest potęga dwójki w skróconym mianowniku. Nieparzysta część licznika musi mieć najwyżej 24/53/113 bitów. Wykładnik najmłodszego bitu wynosi co najmniej −149/−1074/−16494, najwyższego najwyżej 127/1023/16383. Decimal wymaga mianownika 2ᵘ5ᵛ, skali max(u,v) ≤ 28 i przeskalowanego współczynnika < 2⁹⁶. Wstępny filtr 94 bitów na mianownik jest bezpieczny, gdyż 10²⁸ ma 94 bity.
- W Binary najpierw sprawdza się oba tryby dokładne. Dalej dzielenie całkowite z resztą i remis do parzystej uwzględniają przejście do wyższego wykładnika. Dla wartości subnormalnych krok pozostaje stały. [Próby kierowane](v2/edges.py) obejmują połowę pierwszego kroku, remisy z obu stron, największą skończoną wartość, próg przepełnienia, znaki, zera i nieskrócone wejścia. Model ignoruje znak zera IEEE i klasyfikuje brak wyniku skończonego. Nie symuluje flag sprzętowych ani rachunku na NaN.
- Losowania są niezerowe, ze znakiem wybieranym osobno. Mianowniki są dodatnie po skróceniu. W mixed rodzina jest wybierana niezależnie dla obu źródeł. Weryfikacja ma osobne ziarno, więc nie jest końcowym odcinkiem tego samego strumienia. Obejrzano już oba zbiory.
- Dla |a|, |c|, b, d ≤ M i b,d > 0 mamy |ad ± bc| ≤ 2M². Pozostałe składowe czterech działań mieszczą się w M², przy dzieleniu c ≠ 0. Redukcja nie zwiększa żadnej składowej. Zatem wystarcza skala zero i M = ⌊√((2ᵐ−1)/2)⌋. Przy M+1 wybieramy (M+1)/M oraz M/(M+1). Licznik sumy daje resztę 1 modulo M oraz M+1, jest więc względnie pierwszy z mianownikiem. Wyniki to 268447621/134223810 oraz 288230376156257813/144115188078128906. Nieparzysty licznik przekracza limit pola, mianownik ma nieparzysty czynnik większy od 1. Przenoszenie potęg dwójki i tryb binarny nie pomogą. Odejmowanie otrzymuje ten sam kontrprzykład po zmianie znaku. To ostra granica wspólna czterech działań, nie osobna granica mnożenia i dzielenia.
- [Replay](v2/evidence/replay.txt) na Pythonie 3.13.11 potwierdził oba zamrożone hasze oraz sześć sum wyników. Zachowano oryginał. Sprawdzono 2470 celów przez enumerację skal, 17 108 porównań binary64 i 362 historyczne komórki. Plik beta3-source.csv jest identyczny z oryginalnym isolated-timing.csv. Pierwotne verify kontrolowało tylko lewy operand metodą dokładną i nie badało optymalności niedokładnych wyników BestFraction. Nowy audyt obejmuje oba operandy i oddziela wynik względem źródła od wyniku na zapisanych operandach.
- Oryginalny panel PL i nowy panel EN przeszły [testy offline](v2/evidence/browser.txt) w Chromium 145 i Firefoksie 146 przy szerokościach 390 i 1400 px. Dane historyczne E pochodzą z oddzielnego pliku offset-statistics-summary.csv. Braki etykiet pozostają puste lub oznaczone kreską.


## Czas, pamięć i odtwarzanie

[Mała próba](v2/evidence/dr-audit10) 240 par zajęła 0,55 s przy 88 396 KiB maksymalnego RSS raportowanego przez GNU time. [4 800 par](v2/evidence/dr-audit200) zajęło 0,87 s przy 88 744 KiB. Pierwszy [milion](v2/evidence/dr-audit80000) z sześcioma pracownikami i co tysięczną parą w wyroczni zajął 103,67 s przy 89 084 KiB. [Końcowy milion](v2/evidence/final-audit.txt) z ośmioma pracownikami, wzmocnioną walidacją i czterokrotnie większą próbką zajął 112,94 s przy 89 080 KiB. To maksima raportowane dla procesu, bez sumowania równoległych procesów. Statystyki poza liczbą zapytań wyroczni były identyczne we wszystkich 576 komórkach. Wznowienie z 24 zapisanych części odtworzyło identyczny CSV.

Kod i dane są lokalne. Stan pilotażu przed korektami utrwala commit `0770d08`, pierwszą kompletną serię commit `bb9b4be`. W tabelach wykorzystano powtórzenie bez równoległego audytu numerycznego. Środowisko, polecenia, opcje, dane surowe i opis kolumn zawiera [instrukcja v2](v2/README.md). Oryginalny README opisuje etap dostarczony przed kompilacją.
