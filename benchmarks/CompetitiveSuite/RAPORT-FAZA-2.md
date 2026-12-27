# DRNumber.NET · faza 2 · wydajność i skalowanie

**Rekomenduję beta.4 do przeglądu przed publikacją.** Największy zysk daje końcowe zaokrąglanie dużych ułamków DR64. Dwie pełne sumy DR128 przyspieszyły o około 21–23% według ilorazu czasów, poniżej celu 1,3×. Nie wykryłem różnic słów ani statusów względem beta.3. Nadal potrzebna jest zewnętrzna macierz CI.

[Dashboard po angielsku](v3/index.html) · [Dane porównawcze](v3/data/comparison.csv) · [Odtworzenie](v3/README.md) · [Zgodność i wydanie](v3/RELEASE.md) · [Faza 1](RAPORT-FAZA-1.md)

## 1. Stan i zakres

Gałąź lokalna `performance/beta4-arithmetic-scalability` wychodzi z `ee74c107c7ffcd90cab072e4073a3333c2d3fbd3`. Źródła produktu odpowiadają `ebd8dbf8718da282450f14adfe74437face9ac80`. Oddzielne archiwa, kompilacje Release i ponowne pomiary obu wersji zachowują bazę. Sumy kontrolne pilota, wyników i manifestu v2 są zgodne. Wszystkie nowe pomiary są w v3. Lokalny pakiet pochodzi z `ea6fbd4`. Kolejne zmiany dotyczą dowodów i testów.

Najważniejszy wynik dotyczy pełnego zadania z ładowaniem tablicy, dokładnym stanem i jednym zaokrągleniem. Dwa ostatnie wiersze mierzą wyłącznie końcowe kodowanie momentu z dokładnego stanu zapisanych danych. B oznacza zarządzane bajty na zadanie. Błąd źródła to |wynik − cel| / max(1, |cel|). Przedział odnosi się do ilorazu czasów, nie do pojedynczego wywołania.

| Zadanie | beta.3 µs | beta.4 µs | B przed → po | Przyspieszenie [95%] | Błąd źródła obu wersji |
|---|---:|---:|---:|---:|---:|
| DR64 suma 16 | 26,993 | 2,597 | 56 216 → 2 960 | 10,36× [9,97–10,77] | 3,91e−19 |
| DR64 suma 64 | 47,215 | 11,965 | 103 712 → 5 032 | 3,91× [3,69–4,14] | 1,75e−19 |
| DR128 suma 16 | 4,132 | 3,403 | 5 016 → 3 864 | 1,21× [1,15–1,28] | 4,64e−37 |
| DR128 suma 64 | 16,123 | 13,190 | 11 448 → 6 152 | 1,23× [1,18–1,28] | 9,70e−38 |
| DR64 kowariancja | 56,384 | 5,153 | 219 712 → 6 760 | 10,95× [10,61–11,29] | 7,79e−10 |
| DR64 wariancja | 53,688 | 4,847 | 203 944 → 6 520 | 11,05× [10,79–11,33] | 1,03e−9 |

[Mediany, średnie, MAD, SD i zadania/s](v3/data/steady/metrics.csv) · [Trzy pary i przedziały](v3/data/steady/pairs.csv) · [Słowa i błędy](v3/data/key-errors.csv). Wszystkie składniki obu sum dają się zapisać dokładnie. Żaden z 64 operandów przesuniętej kowariancji nie mieści się dokładnie w DR64. Błąd samego kodowania to zaledwie 8,35e−21 dla kowariancji i 3,59e−20 dla wariancji. Przyspieszenie kodera nie przywróci utraconych cyfr źródła.

## 2. Izolacja i niepewność

BenchmarkDotNet 0.15.8 działa poza procesem. Przypięte SDK 10.0.405, .NET 10.0.16, Linux x64, Ryzen 7 9800X3D. Restore wygenerowanego projektu net10.0 i odwołanie do projektu były poprawne. Wielowęzłowy MSBuild zatrzymywał się przy GetTargetFrameworks z zerowym licznikiem błędów. W piaskownicy gniazdo Unix zwracało EPERM. Na hoście strace pokazał udane połączenie węzła. Osobno zadziałały -m:1, BuildInParallel=false i ograniczenie liczby procesorów do jednego. Wybrałem BuildInParallel=false. Powielone archiwa pod katalogiem rozwiązania powodowały drugi, niezależny błąd odkrywania csproj. Pomogły oddzielne korzenie. Domyślne props, optymalizacja i brak repozytoryjnych targets nie wymagały zmian. Procesom nie nadano wyższego priorytetu. [Diagnostyka](v3/data/build.txt)

Dla każdej wersji wykonano po 320 izolowanych przypadków na jednym oraz dwóch procesorach logicznych. Krótkie 12 ms z MemoryDiagnoser służą rozpoznaniu. [Dwa dłuższe przypadki BDN](v3/data/long.csv) mają po trzy procesy i pięć iteracji po 120 ms. InProcessEmit fazy 1 z wyłączonym tieringiem pozostaje osobną serią historyczną.

[Progi](v3/GATES.md) zapisano przed próbami. W panelu sparowanym kolejność wersji to AB, BA, AB. Raportuję medianę 15 średnich z przedziałów czasowych, a przyspieszenie jako średnią geometryczną trzech ilorazów median procesów. Przedział t dla logarytmów ma dwa stopnie swobody. Pięć iteracji w procesie nie daje pięciu niezależnych uruchomień. Przedziały są orientacyjne, bez korekty wielokrotnych porównań. Nie wyznaczam ogona opóźnień.

| Seria A1 | DR64 16 | DR64 64 | DR128 16 | DR128 64 | Uwagi |
|---|---:|---:|---:|---:|---|
| [main](v3/data/main/pairs.csv) | 6,09 | 2,10 | 1,50 | 1,30 | 120 ms, 1 CPU, inne prace na hoście |
| [confirm](v3/data/confirm/pairs.csv) | 6,33 | 2,39 | 1,10 | 1,02 | 135 ms, 1 CPU, mniejsze obciążenie |
| [dual](v3/data/dual/pairs.csv) | 3,15 | 3,74 | 1,21 | 1,19 | 115 ms, 2 CPU, przejście między warstwami |
| [steady](v3/data/steady/pairs.csv) | 10,36 | 3,91 | 1,21 | 1,23 | 140 ms, 2 CPU, dodatkowe 800 ms rozgrzewki na przypadek |

Wybrałem steady do oceny rozgrzanego procesu po zaobserwowaniu zmiany tempa w trakcie dual. W pierwszej komórce dual przedział wyniósł 0,38–25,91×. W steady ten sam kod pomiaru dostał dodatkowy czas przed kalibracją obu wersji. To decyzja po obserwacji danych. Wyników z różnych warunków nie łączę. Host jest współdzielony, przypięcie wątków nie rezerwuje rdzenia.

## 3. Wpływ JIT

[192 kontrole na konfigurację](v3/data/runtime/metrics.csv) obejmują po 64 szybkie, typowe i trudne komórki. Dodatkowo wykonano [12 kluczowych zadań](v3/data/runtime-key/metrics.csv). Poniżej mediana 24 komórek danego typu beta.3 w ns/op. Krótkie interwały z delegatem uwzględniają jego koszt. A1 i A2 są nominalnie równoważne. Jawne ustawienia oraz liczby CPU są w plikach txt obok CSV.

| Typ | A1 domyślnie | A2 tier + PGO | A3 bez PGO | A4 bez tieringu | A5 AOT |
|---|---:|---:|---:|---:|---:|
| double | 14,14 | 14,16 | 3,37 | 1,57 | 1,38 |
| decimal | 26,88 | 27,11 | 18,14 | 15,77 | 16,36 |
| Rationals raw | 82,88 | 83,45 | 78,16 | 23,85 | 21,60 |
| ERational raw | 160,34 | 159,18 | 125,99 | 92,83 | 75,77 |
| DR64 Best | 170,31 | 170,60 | 110,13 | 19,35 | 22,82 |
| DR128 Best | 280,97 | 277,34 | 242,72 | 29,12 | 38,86 |

Dla Shared/Add Rationals wyprzedza DR64 w A1–A2, a DR64 wyprzedza Rationals w A3–A5. Dla Large/Divide DR128 wyprzedza Rationals w A4, przegrywa w pozostałych. [Kolejność per zadanie](v3/data/order.csv). Wynik krótkiego panelu nie przesądza o wydajności rozgrzanego serwera.

## 4. Koszt operatorów

[BDN beta.4 przy dwóch CPU](v3/data/operators2.csv), mediana median ośmiu profili, ns/op. Ostatnia kolumna to dokładne wyniki z 10 240 obserwacji na metodę łącznie z konstrukcją w odpowiadającym panelu poprawności fazy 1. Wiersze raw mają różne gwarancje normalizacji. Nie porównuję ich z eksportem kanonicznym jako identycznych kontraktów.

| Metoda | Konstrukcja | + | − | × | ÷ | Dokładne |
|---|---:|---:|---:|---:|---:|---:|
| double | 3,98 | 3,80 | 3,82 | 3,83 | 3,93 | 2 344 |
| decimal | 39,62 | 13,24 | 12,81 | 30,28 | 55,13 | 3 342 |
| Rationals raw | 19,50 | 89,49 | 91,41 | 78,27 | 77,43 | 10 240 |
| ERational raw | 61,24 | 212,06 | 220,14 | 148,76 | 165,50 | 10 240 |
| DR64 Best | 63,25 | 140,14 | 145,64 | 154,97 | 133,46 | 9 171 |
| DR64 Binary | 63,18 | 140,37 | 143,94 | 156,81 | 135,52 | 9 171 |
| DR128 Best | 90,89 | 263,58 | 280,91 | 238,19 | 232,67 | 10 240 |
| DR128 Binary | 88,81 | 266,37 | 281,83 | 236,66 | 244,84 | 10 240 |

[Po jednym CPU](v3/data/operators.csv) czasy są inne. Mediana narzutu beta.4 dla komórek DR wyniosła tam +3,84%, a przy dwóch CPU −0,11%. W panelu podstawowym 96 operacji początkowe +5,48% przy 7 ms przekroczyło próg. Dłuższy pomiar 15 ms dał +0,75%, 27 ms na dwóch CPU −0,07%, A4 −0,36%. [20 długich kontroli](v3/data/retest/pairs.csv), w tym 18 podejrzanych przypadków, nie potwierdziło powtarzalnej straty ponad 10%. W żadnej z par istotna ścieżka 0 B nie zaczęła alokować. Akceptuję wyniki z zastrzeżeniem wrażliwości krótkich serii na JIT. Nie ma gwarancji braku spowolnienia w dowolnym środowisku.

## 5. Wąskie gardła beta.3

[Zestawienie top 20](v3/data/rank.csv) obejmuje osobne listy dla DR64, DR128, alokacji, narzutów i najkorzystniejszych relacji względem obu bibliotek. Dane wejściowe to 320 operatorów, 106 rozszerzeń i 182 pomiary etapów fazy 1. [Ślad 160 komórek DR na wersję](v3/data/scalar-trace.csv) zawiera typ operandów, maksymalne pola zredukowanego źródła i rozstęp rzędów. Żadna z tych zwykłych komórek nie weszła do kodera BigInteger. Przykładowo Large/Divide wymaga w DR64 256 przybliżeń stałej szerokości, a w DR128 wszystkie wyniki są dokładne.

[EventPipe beta.3](v3/data/event3.txt) przypisał wyłącznie Array.Copy 7,76% próbek, BigIntegerCalculator.Gcd 6,99%, BigInteger.DivRem 4,92%. [Beta.4](v3/data/event4.txt) ma inną strukturę próbek. Procentów nie wolno odejmować jako oszczędności czasu. [Próby etapów](v3/data/stages2.csv) rozdzielają obliczenie rzędu, dwa rodzaje wyznaczania sąsiadów, resztę, porównanie, wymuszony remis i rekonstrukcję pól. Dla DR64 sumy 64 pojedynczy pełny przebieg kosztował w tej próbie 1 126 ns i 1 400 B, propozycja z czołowych bitów 154 ns i 64 B. Przymusowy remis kosztował około 3 ns. To sondy komponentów, nie rozłączne udziały czasu produktu.

[Histogram](v3/data/widths.csv) jest symulacją całkowitoliczbową. Suma 16 daje 145/148 bitów, suma 64 ma 450/457, kowariancja 1 250/1 259. Pozostawienie dokładnej reszty i końcowego porównania w BigInteger jest uzasadnione. Stałe 192 lub 256 bitów nie obejmą tych wszystkich danych. [Koszt dzielenia, NWD, mnożenia i przesunięć](v3/data/profile.csv) oraz [pełny panel etapów](v3/data/phases.csv) rozróżniają konstrukcję, akumulację, redukcję, kodowanie i eksport. Wymuszony fallback stanowi punkt odniesienia. Nie wyodrębnia samej nieudanej próby bez kosztu jej otoczenia.

## 6–8. Decyzje i uzasadnienie matematyczne

**ACCEPT — dwa wykładniki i sprawdzany przedział.** Dla dodatniej wartości x=n/d niech h=⌊log₂ x⌋. Nowa ścieżka wymaga obu dozwolonych wykładników h i h+1. Oba końce przedziału [2ʰ,2ʰ⁺¹] są reprezentowalne. Punkt zewnętrzny przegrywa z bliższym końcem. Wewnątrz przedziału przy wykładniku j<h przejście do h mnoży mianownik przez 2^(h−j), najwyżej do wartości licznika. Przy j>h+1 przejście do h+1 mnoży licznik najwyżej do mianownika. Zatem żadna osiągalna wartość konkurencyjna nie znika.

Dla pola m=28 lub 58 limit obu części wynosi 2^m−1. Wspólne obcięcie do 64 lub 128 bitów służy wyłącznie do proponowania sąsiadów. Kolejne przybliżenia ułamka łańcuchowego mają wyznacznik ±1. Każdy punkt ściśle między nimi wymaga dodatniej całkowitej kombinacji ich wektorów. Już medianta przekracza co najmniej jeden limit. Pełne reszty a·q−b·p i a·s−b·r sprawdzają, czy źródło rzeczywiście leży między sąsiadami. Niepełna para, ten sam znak reszt lub skrajny wykładnik przywracają dawną ścieżkę. Do wyboru nie użyto double.

Błąd kandydata po pominięciu wspólnego d to |a·q−b·p| / (q·2^max(0,−j)). Porównania są dokładne. Remis z wartością binarną pozostawia wartość binarną. Między ułamkami pierwszeństwo ma najniższy dozwolony wykładnik po usunięciu potęg dwóch, następnie mniejszy moduł. Iloczyn pól z jedną korektą bitową wymaga najwyżej 117 bitów. Ostateczne pola powstają dopiero dla zwycięzcy. [Model niezależny](v3/mini.py) wyczerpał 30 884 przypadki dla 2–6 bitów. Wyrocznia pełnego formatu używa niezależnego wyszukiwania binarnego i Stern–Brocota.

**ACCEPT — exact-or-fail.** Obie polityki kończą pracę na dokładnym zapisie przed wyborem przybliżenia. Dla zredukowanych pól szerszych niż 128 bitów wystarczy przejść przez wspólną część i porównać odkodowany wynik z dokładnym źródłem. Każde przybliżenie zostanie odrzucone. BestFraction publicznych operacji przybliżonych pozostaje bez zmian.

**ACCEPT — NWD dużych nieparzystych składników.** Po normalizacji obie liczby są nieparzyste. Odjęcie mniejszej od większej zachowuje NWD, a czynniki 2 różnicy są obojętne dla nieparzystego dzielnika. Kończymy, gdy choć jedna liczba mieści się w ulong. Wtedy działa dotychczasowe Gcd. Nie zmieniono kolejności sumowania, semantyki Merge, limitów ani anulowania.

**REJECT — bezwarunkowe dalsze odejmowanie i zerowanie dodatniego wykładnika siatki.** Pierwszy [prototyp](v3/data/stein/pairs.csv) dawał 5–7% przy 16 i 1–3% przy 64 składnikach, ale nie ma powodu zastępować wyspecjalizowanego dzielenia, gdy jeden argument jest już mały. Zachowałem ograniczony wariant. [Eksperyment z siatką](v3/grid.sh) dawał DR64 około 18 zamiast 80 µs dla 4 096 liczb z parzystym pierwszym licznikiem. Dla dużych potęg dwóch czas wzrósł z 16 do 69 µs i pojawiło się 64 B. Ten wariant odrzucono po naruszeniu bramki. Nie wprowadzono nowego systemu wielkiej precyzji, arbitralnych limitów kandydatów ani przybliżonych testów błędu.

## 9–12. Co przyspieszyło i ile kosztuje pamięć

[Panel 226 pomiarów etapów](v3/data/cleanBatch/metrics.csv) działa na jednym CPU z krótką kalibracją. Poniżej mediany tej samej serii, bez mieszania z rozgrzanym panelem głównym. Alokacje obejmują cały mierzony kod zarządzany. Nie można z nich wyprowadzić liczby obiektów BigInteger.

| Przypadek | µs beta.3 → beta.4 | B beta.3 → beta.4 |
|---|---:|---:|
| DR64 Best z ułamka sumy 16 | 77,27 → 2,80 | 55 104 → 1 848 |
| DR64 Best z ułamka sumy 64 | 89,12 → 3,85 | 101 904 → 3 224 |
| DR128 Best z ułamka sumy 16 | 7,11 → 6,62 | 3 776 → 2 624 |
| DR128 Best z ułamka sumy 64 | 9,66 → 7,40 | 9 128 → 3 832 |
| DR64 DotProduct 16 | 101,45 → 18,09 | 79 984 → 3 560 |
| DR64 TrySumExact 16 | 92,04 → 13,42 | 56 064 → 1 784 |
| DR128 TryDotProductExact 16 | 25,70 → 17,74 | 8 416 → 2 056 |
| DR128 DotProduct 64 | 120,10 → 119,95 | 17 480 → 7 096 |
| DR64 pełna kowariancja z tablic | 226,85 → 83,92 | 280 152 → 67 200 |
| DR64 pełna wariancja z tablic | 166,72 → 58,57 | 222 144 → 24 720 |

W beta.3 DR64 analizował odpowiednio 56, 54 i 52 wykładniki dla sumy 16, sumy 64 i kowariancji. DR128 miał już wyszukiwanie na dwóch wykładnikach. W [pomiarze faz](v3/data/phases.csv) beta.4 aktualizacja stanu DR128 dla 64 składników zajmuje 64,48 µs, a kodowanie Best 7,63 µs. Optymalizacja samego kodera ma więc ograniczony wpływ na całość. TryExact mierzy również porażkę reprezentowalności. W przypadku sum zmiennych nie wolno utożsamiać jej z otrzymaniem dokładnego słowa.

Przy 16 składnikach nowy ExactAccumulator kosztuje 11,23 µs i 768 B, użycie po Clear 11,11 µs i 0 B, ToFraction 0,47 µs i 192 B. Merge z gotową połową kosztuje 4,78 µs i 0 B. Kontrolowana aktualizacja pozostała w okolicy 11,5 µs i 2 616 B, odrzucenie po ośmiu elementach 4,37 µs i 816 B. Snapshot momentów kosztował 3,78 µs i 984 B. Nie stwierdzam poprawy każdej fazy. Ładowanie DR64 int-ratio dało niepokojący wynik w krótkiej próbie. Po ponownej rozgrzewce 0,984× [0,949–1,021] nie potwierdziło dużego spowolnienia.

[JIT](v3/data/jit4.txt) wygenerował dla nowej metody i funkcji lokalnej 2 081 + 661 B w FullOpts. Rozmiar AddTerm w tym zrzucie pozostał równy 1 646 B. [DisassemblyDiagnoser](v3/data/disassembly.txt) dla dwóch operatorów po początkowym pustym eksporcie w piaskownicy zadziałał na hoście. Cały wykonywalny panel Native AOT urósł z 2 636 472 do 2 640 568 B. [AOT](v3/data/native/pairs.csv) dał dla sum 16/64 odpowiednio 11,62×/4,16× w DR64 i 1,40×/1,20× w DR128. Nie jest to rozmiar samej biblioteki.

## 13–14. Skalowanie

[Pełne dane](v3/data/scale.csv) obejmują 16, 64, 256, 1 024, 4 096, 10 000, 100 000, milion i 10 milionów. Dla skalowania wyłączono tiering. Jest to diagnostyka przepustowości, z jednym procesem na typ, rozmiar i rodzinę. Największe wiersze mają jedną mierzoną iterację po próbie wstępnej. Nie używam ich do bramek wydania.

| Wspólny mianownik 1009, 10 mln | Tablica MB | Suma ms | B zapytania | Błąd względny |
|---|---:|---:|---:|---:|
| checked long ze skalą | 80 | 2,17 | 0 | 0 |
| double | 80 | 3,95 | 0 | 7,44e−13 |
| decimal | 160 | 59,17 | 0 | 7,90e−26 |
| DR64 Best | 80 | 188,63 | 64 | 0 |
| DR128 Best | 160 | 208,95 | 64 | 0 |

Oba DR zwróciły −4403/1009. Tworzenie tablic trwało 127,70 i 163,92 ms, kopiowanie 3,02 i 8,53 ms, odczyt losowy 27,93 i 59,69 ms. Iloczyn skalarny wektora z sobą kosztował 218,25 i 274,25 ms. Dla wariancji DR128 zużył 280 B wobec 160 000 304 B DR64, dla kowariancji z sobą 344 B wobec 320 000 392 B. Mniejszy element nie gwarantuje mniejszej alokacji podczas redukcji. [RSS całych procesów](v3/data/rss.csv) uwzględnia środowisko, kopie i bufory. Nie jest rozmiarem tablicy.

Dla DR64 koszt zamortyzowany jednego sumowania tego zbioru przy 1, 10, 100, 1 000 zapytań wynosi według modelu 316,33, 201,40, 189,91 i 188,76 ms. [Ponowne użycie](v3/data/reuse.csv) rozróżnia pomiar powtórzeń i model. Dla dużych zbiorów model dzieli przygotowanie przez liczbę zapytań. Nie wykonano tysiąca pełnych przebiegów po 10 milionach elementów.

| Zmienne mianowniki, 4 096 | Suma ms | Zarządzane B | Błąd względny |
|---|---:|---:|---:|
| double | 0,00156 | 0 | 4,82e−15 |
| decimal | 0,0131 | 0 | 1,23e−27 |
| binary128 | 0,0386 | 0 | 3,78e−33 |
| GMP z eksportem | 2,706 | 8 352 | 0 |
| BigInteger rational | 19,348 | 29 773 648 | 0 |
| DR64 Best | 19,812 | 141 904 | 1,62e−17 |
| DR128 Best | 19,875 | 142 440 | 5,39e−36 |
| Rationals | 66,365 | 25 366 968 | 0 |
| ERational | 1 509,196 | 2 537 774 536 | 0 |

[Dokładny stan](v3/data/state.csv) osiągnął 22 072 i 22 071 bitów licznika i mianownika. Zatrzymanie na tym rozmiarze jest celowe. 1 258 wierszy OK, 46 RESOURCE_LIMIT, brak timeoutu. Ograniczenia procesu i pamięci są w [skrypcie](v3/scale.py). Typy elastyczne i natywne mają w skalowaniu panel sum i przygotowania do miliona, a nie pełny iloczyn kartezjański wszystkich operacji. Sortowanie obejmuje kopię do miliona. Pełny zestaw operacji tablicowych dotyczy typów stałego rozmiaru ze wspólnym mianownikiem. Duża kowariancja z sobą mierzy koszt innej ścieżki dla tego samego wektora. Dwa różne wektory są w teście przesuniętych momentów.

## 15. Kiedy DR128 wygrywa

W [mapie](v3/data/map.csv) przy BestFraction DR128 miał mniejszy czas pełnego zadania w 93 z 304 scenariuszy, mniejsze alokacje w 83, a jednocześnie krótszy czas, mniej B i mniejszy błąd w 70. To obserwacje diagnostyczne z określonej siatki, bez testu istotności dla każdego punktu. Przykład ID 1 ma 16 składników, pola 10/10 bitów, wykładnik −100. DR64 zapisał dokładnie 0/16, potrzebował 11,25 µs i 12 128 B. DR128 zapisał 16/16 i dokładną sumę w 1,18 µs przy 408 B. W Large/Divide BDN otrzymano 365 ns DR128 Best wobec 1 263 ns DR64 Best, odpowiednio 256 i 0 dokładnych wyników na 256. W Shared i Repeated po rozgrzewce DR64 był szybszy.

Do zbiorów z małymi polami i ograniczoną pamięcią wybierałbym DR64. Dla rozpiętych wykładników, iloczynów większych pól lub momentów najpierw sprawdziłbym DR128. Mapa rozdziela rozmiary pól, przesunięcie, odstęp, liczbę składników, pulę mianowników i zadany udział dyadyczny. Nie jest pełną siatką wszystkich kombinacji. Nie ma jednego monotonicznego progu.

## 16–17. Polityka i dokładność

W każdym wierszu jest 304 scenariuszy. Polityka obowiązuje przy tworzeniu i na końcu. Kwantyle dotyczą błędów względem źródła, nie czasu. Liczba wejść do BigInteger obejmuje konstrukcję i sumę ze śladu oddzielnej kompilacji.

| Typ i polityka | Dokładne | Mediana błędu | P95 | P99 | Mediana pełna ns | Mediana B | BigInteger |
|---|---:|---:|---:|---:|---:|---:|---:|
| DR64 Binary | 25 | 5,42e−19 | 2,04e−16 | 3,33e−16 | 7 796 | 7 824 | 2 818 |
| DR64 Best | 25 | 5,41e−19 | 1,41e−16 | 2,78e−16 | 9 084 | 8 044 | 3 035 |
| DR128 Binary | 64 | 8,86e−47 | 1,17e−34 | 1,87e−34 | 7 772 | 4 248 | 1 974 |
| DR128 Best | 64 | 7,04e−49 | 2,80e−35 | 9,19e−35 | 10 752 | 7 580 | 1 992 |

DR64 dał identyczne słowo w 244/304 (80,26%), różne w 60 (19,74%), oba dokładne w 25 (8,22%). Best poprawił 59 wyników, pogorszył 1. DR128 dał identyczne 153 (50,33%), różne 151 (49,67%), oba dokładne 64 (21,05%). Best poprawił 151. Nie było równych błędów z innym słowem. Mediana ilorazu błędów Binary/Best po wykluczeniu zer wynosi 1,00 i 3,21. Mediana sparowanego kosztu Best/Binary to 1,023 i 1,248.

Wyjątek DR64 ID 176 ma 0/16 dokładnych wejść. Błąd końcowy względem własnego stanu maleje z 3,10e−25 do 1,03e−25. Błąd względem źródła rośnie z 4,3791574e−19 do 4,3791594e−19. Polityki zmieniły już operandy. Niezależna wyrocznia nie wskazała naruszenia najbliższego wyniku.

| Liczba spełniających próg | 10⁻³ | 10⁻⁶ | 10⁻⁹ | 10⁻¹² | 10⁻¹⁵ | 10⁻¹⁸ | 10⁻²⁴ | 10⁻²⁸ | 10⁻³² | dokładny |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| DR64 Binary | 304 | 304 | 304 | 304 | 304 | 161 | 123 | 119 | 107 | 25 |
| DR64 Best | 304 | 304 | 304 | 304 | 304 | 166 | 127 | 120 | 108 | 25 |
| DR128 każda | 304 | 304 | 304 | 304 | 304 | 304 | 304 | 304 | 304 | 64 |

W pobliżu zera każda polityka dała 3 zaniki DR64 i 1 DR128. Dla ID 293 DR64 błąd bezwzględny wynosi 1,20e−324, względny 1. Próg znormalizowany może ukryć całkowitą utratę sygnału. [Wyniki według grup](v3/data/policy.csv) i [ścieżki](v3/data/paths.csv).

Binary ma sens przy luźnej tolerancji lub gdy koszt końcowego wyszukiwania dominuje. BestFraction jest właściwe, gdy błąd ostatniego zaokrąglenia ma znaczenie. W sumie 16 DR64 zmniejszył się z 8,01e−18 do 3,91e−19. Dla wymagania ścisłej dokładności należy sprawdzać każde wejście oraz wynik przez TryExact lub wyeksportować ułamek. Sama dokładność sumy zapisanych wartości nie gwarantuje dokładności danych wejściowych.

## 18–19. Konkurencja i granice porównania

Dla miliona wartości o wspólnym mianowniku DR64 sumuje dokładnie w 19,28 ms, zużywa 8 MB na operandy i 64 B na zapytanie. ERational z tą samą wartością końcową potrzebował 77,10 ms i około 557 MB alokacji, oprócz tablicy referencji i obiektów. Tutaj DR64 wygrywa w czasie i alokacjach. Rationals i własny BigInteger rational sumowały w 12,63 i 7,43 ms przy 0 B na zapytanie, lecz ich tablice zajmowały po 32 MB. Skalowane liczby całkowite wygrywają dla znanej siatki, jeżeli można dowieść zakresu albo sprawdzać przepełnienie. Jeśli wystarcza tolerancja, double jest zdecydowanie szybszy. Dla rosnących ułamków GMP zapewnia konkurencyjny czas i pełny wynik dokładny. [Błędy sum](v3/data/sum-errors.csv)

W mixed-64 ERational 1.8.2 ma publiczne Add, ToLowestTerms, Numerator, Denominator i Gcd na EInteger. Surowy mianownik w wariancie ze skrótem ma 576 bitów, po redukcji 16. W [trzech procesach](v3/data/phases.csv) utworzenie tablicy kosztowało 5,07 µs, zwykłe dodawanie 28,85 µs, wariant ze wspólnym mianownikiem 30,58 µs, redukcja w każdym kroku 33,41 µs, co osiem 53,46 µs. Samo Gcd kosztowało 64,00 ms, ToLowestTerms 65,82 ms i około 67 MB alokacji. Eksport przez bajty z redukcją po stronie BigInteger trwał 0,99 µs. Ten szczególny koszt publicznej normalizacji nie opisuje zwykłego dodawania. [Osobna próba bez tieringu](v3/data/stages2.csv) rozdziela dostęp do pól, bajty surowe i po normalizacji.

Rationals 2.3.0 zużyło w tym profilu 2,19 µs na konstrukcję, 9,29 µs na akumulację ze skrótem, 0,24 µs na CanonicalForm, 10,58 µs na pełne zadanie. Osobna próba zwykłego operatora bez tieringu widnieje w stages. GMP w panelu faz zwraca obie liczby po eksporcie, 2,40 µs z gotowych danych i 6,35 µs od wejścia. Nie uwzględniam wyniku skrótowego jako pełnego ułamka. Dla 4 096 zmiennych mianowników przygotowanie GMP wymagało 196 864 B natywnie, ponowne zapytanie po rozgrzaniu 0 B natywnie i 8 352 B zarządzanych. [Liczniki natywne](v3/data/native.csv). binary128 przekazuje komplet 128 bitów wyniku przybliżonego. Czasy pełnego zadania, operatorów raw, redukcji i progów jakości stanowią osobne kategorie.

## 20. Zgodność i decyzja wydawnicza

- Wersje porównane bezpośrednio na milionie par z fazy 1 dały identyczne słowa i statusy dla 24 mln obserwacji. Wszystkie 576 agregatów odtworzono. Dochodzi 1 200 nowych par z osobnego ziarna po zamknięciu algorytmów, czyli 28 800 obserwacji. [Świadkowie i skróty strumieni](v3/data/witness.csv) oraz [pełne agregaty](v3/data/replay.csv).
- Wyrocznia objęła 45 930 skończonych obserwacji BestFraction z odtworzenia oraz 13 869 świeżych. Dla wartości dokładnych sprawdzano równoważność liczbową względem wyroczni, a zgodność surowych słów zawsze względem beta.3. Kontrola Binary i statusów jest niezależna w Pythonie. Próbka wyroczni nie obejmuje wszystkich 24 mln.
- Pełny audyt w obu trybach, 1 288 certyfikowanych remisów z uwzględnieniem znaków, granice, fuzz, zasoby, anulowanie, Merge i 672 dodatkowe wejścia na tryb przeszły. [79 wykrytych mutantów](v3/data/mutations.txt), w tym 8 nowych. Pierwszą próbę błędu NWD przepuścił test wyłącznie wartości. Dodany świadek IsWide wykrywa za wczesną promocję. Dwa końcowe testy TryExact uruchomiono w obu trybach po pełnym audycie bez zmian produktu.
- [API, układ, JSON, Generic Math i format binarny](v3/data/compatibility.txt) zachowują wzorzec 688 wpisów. Rozmiary 8 i 16 B, zero nowych zależności produktu. Konsument z pustej pamięci pakietów, przykłady, AOT Linux x64, symbole i dwa odrębne katalogi budowy przeszły. [Skróty pakietów](v3/data/packages.sha256). Ostatni strumień porównawczy korzystał z DLL zgodnej bajtowo z pakietem.
- [Dashboard](v3/index.html) działa offline w [Chromium i Firefoksie](v3/data/browser.txt) dla 390×844 i 1440×900. To widoki testowe. Utrzymano połączenie z nienaruszoną wersją fazy 1.

Wyniki uzasadniają lokalnego kandydata beta.4. Przed publikacją pozostaje weryfikacja poza tym hostem. Macierz CI zachowuje Linux, Windows i macOS na x64 i arm64. Lokalnie wykonano Linux x64. Nie było pushu, PR, merge, tagowania, wydania publicznego ani wdrożenia.

## 21. Przed 1.0

Uruchomić sześć środowisk, potwierdzić koszt rozgrzewki na drugim procesorze i ocenić piki alokacji Statistics64 przy utracie wspólnej skali. Dalsza optymalizacja DR128 powinna zacząć się od aktualizacji i redukcji szerokiego stanu. Warto zbadać ponowny wybór siatki dopiero przy udowodnionej możliwości przeskalowania prefiksu. Wyniki nie uzasadniają zmiany formatu ani domyślnej polityki. [Checklista](v3/RELEASE.md) oddziela weryfikację lokalną od wydania.

## 22. Faza 3 · Real-World Workloads

1. Rozliczenia podatku i rabatów z wymaganą regułą zaokrąglania, eksportem i porównaniem ze skalowanymi liczbami całkowitymi.
2. Telemetria z dużym offsetem i małym sygnałem. Osobno błąd czujnika, konwersji, sumy, wariancji i kowariancji dwóch różnych zmiennych.
3. Potoki CSV/JSON od odczytu do raportu, z przerwaniem, limitami pamięci, scalaniem partycji i powtarzalnością wyniku.
4. Ułamki o rosnących mianownikach, z jawnym limitem stanu i porównaniem do GMP oraz kanonicznego eksportu. Oddzielnie usługa rozgrzana, krótki CLI oraz Native AOT.

## Historia i odtworzenie

| Commit | Zakres |
|---|---|
| ee74c10 | zamknięta faza 1 |
| 45c2d8a, 458d921 | kryteria i izolacja BDN |
| 53af9f1, 0862dfe | profil, zbiory kontrolne, wyrocznia i modele |
| d9f3be4 | certyfikowane przedziały BestFraction |
| 0af860b, 0651974 | eksperyment NWD, redukcje i dokładne próby |
| ea6fbd4 | źródła pakietu 0.9.0-beta.4 |
| bb6bb4b | skala, odrzucony wariant i mapy |
| 8586363, 4a55bbb | weryfikacja, dashboard i świadkowie TryExact |
| f1dee4a | odtworzenie i dokumentacja wydania |

Z katalogu v3 uruchomić `sha256sum -c manifest.sha256` i `python3 verify.py`. [Instrukcja generowania](v3/README.md) podaje komendy i ustawienia. Pełne ślady, JSON BDN, logi i pośrednie kompilacje pozostają lokalnie w `.artifacts/phase2`. Pakiety, symbole i SHA256SUMS są w podkatalogu `release`. W Git pozostają generatory, warunki prób, surowe interwały, skróty, świadkowie i agregaty.
