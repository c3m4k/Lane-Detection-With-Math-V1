# SelfDrivingSystem V2

## Tek tıkla sistem testi

**TamTest.cmd** dosyasına çift tıkla. Önce V2 Unity projesini kaydedip kapat ve çalışan V2 C++ uygulamasını durdur. Normal başlatma adımlarını test sırasında uygulama. Test başlatıcısı Unity ve C++ süreçlerini kendisi açıp kapatır. Python 3.9+, mevcut Release derlemesi, model ve grafik aygıtı gerekir. Farklı Unity kurulumu için UNITY_EDITOR ortam değişkenine Unity.exe dosyasının tam yolunu yaz.

Tarayıcıda açılan Canli.html her 5 saniyede güncellenir. Unity arka planda çalışır. Tarayıcıyı kapatmak testi durdurmaz. Test bitince sayfa Rapor.html dosyasına yönlenir. Her oturum için TestRuns altında ayrı bir klasör oluşturulur. results.json, Unity günlükleri, CSV kayıtları ve grafikler buradadır. Klasör adındaki zaman test başlangıcıdır. Eski work dosyaları kullanılmaz. Başarılı çıkış kodu 0, başarısız veya eksik test için 1. Çalışmayı kesmek için konsolda Ctrl+C kullan. Devam eden test eksik kalabilir.

| Grup | Kontrol |
|---|---|
| Bus | Paylaşımlı bellek, dört GPS sınır girdisi, yanıt numarası ve durma |
| Watchdog | En az 30 yanıttan sonra C++ kapatılır. Bir saniye sonra komut zaman aşımı, sıfır motor torku ve fren aranır |
| Traffic | Duran araç, ani fren, dur-kalk, takip, şeride giren araçta acil fren, yan şerit ve dört park senaryosu |
| Straight | 320 m test yolu, 58–62 km/sa aralığında en az 10 örnek, çizgiden en fazla 1 m sapma ve hedefte duruş |
| Market, North, East | Haritadaki beklenen cep, en fazla 50 cm merkez hatası, 5° yön toleransı ve durma |
| City | Otomatik park kapalı, virajda hedef hızı düşürme, 3 m altında rota sapması ve GPS hedefine 2 m içinde durma |

17 sonuç üretilir. Her sürüş için ana aracın gövde teması sıfır olmalı. Üst hız sınırı 60 km/sa, ölçüm kabul toleransı 2 km/sa. Eşikler simülasyon için belirlenmiştir. Test fiziksel araç güvenliği, tüm olası rotalar, nesne sınıflandırma doğruluğu veya diğer araçların kendi aralarındaki temasları doğrulamaz. Hız grafikleri PI denetleyicisinin sürüşteki etkisini gösterir.

Seçili grupları çalıştırmak için V2 klasöründe örneğin `python -B TamTest.py --open Traffic City` kullan. Sadece raporu yeniden oluşturmak için tamamlanmış bir oturumun klasör yolunu `python -B TestReport.py "TestRuns/oturum-klasörü"` komutunda kullan.

## Başlatma
1. Unity Hub ile Unity klasörünü 2022.3.62f3 sürümünde aç. Assets/Scenes/SampleScene.unity sahnesinde Play tuşuna bas.
2. CPP/RunV2.cmd çalıştır. CUDA modelinin yüklenmesini bekle.
3. Araç üzerindeki SelfDriveCController içinde GPS Destination Position seçip Calculate GPS düğmesine bas. Yeni rota aynı düğmeyle gönderilebilir.
4. C++ görüntü penceresinde Q ile çık. Play durduktan sonra C++ sürecini kapat. Aynı anda tek V2 oturumu kullan.

## Şehir içinde hareketli trafik ve park

SampleScene içinde car_9 → SelfDriveCController üzerindeki Scenario değerini Off bırak. City Enabled etkin olduğunda şehir trafiği seçilir. City Car Count varsayılan olarak 6 ve 0–10 arasında ayarlanabilir. Bu alanları Play öncesinde düzenle. Mevcut kamera ve yol ağı korunur. Play sırasında City | Roads and traffic altında üç yol bölümü, ağaçlar, banklar, işaretler, park eden ve hareket eden araçlar kurulur. Edit modunda eski yerleşim görünür. Hareket Calculate GPS ile başlar. City Enabled kapatılırsa eski yol geometrisiyle çalışır.

Park istemiyorsan Auto Park kapalı kalsın. Açarsan Parking Zone ile bölge seç. Any erişilebilir ilk uygun cebi arar. Araç yalnızca geçmekte olduğu yöndeki ceplere girer. GPS hedefini seçtiğin bölümün ilerisine ayarla. Park tamamlanınca rota orada biter. Aynı GPS hedefiyle tekrar yola çıkış veya geri park planlanmaz.

| Parking Zone | Denenen GPS hedefi X / Y / Z | Yol kesimi | İlk yerleşim |
|---|---|---|---|
| Market | 26,5 / 0 / 23,5 | Alt batı | P1 dolu, P2 boş |
| North | −7,7 / 0 / 266,2 | Üst batı | P1 boş, P2 dolu |
| East | 70,7 / 0 / 195,5 | Üst doğu | P1 dolu, P2 boş |

CityNetwork, çevreyi oluşturur ve sağ şeritlerde tek yönlü bir çevrim üzerinde trafik üretir. Diğer araçlar kinematik hareket eder. Yaklaşan kavşak ve trafik için hızları ayarlanır. Senaryo üreticisi ana aracın pozunu diğer sürücülerin yol vermesi için kullanır. Ana sürüş denetleyicisine NPC listesi veya doluluk bayrağı verilmez. Park etmiş araçlar her Play başlangıcında aynı ceplere yerleştirilir.

### Sensör ve harita ayrımı

- Unity ön kamerayı C++ tarafına aktarır. YOLOPv2 yol/şerit bilgisi ve harita doğrultusu birlikte direksiyonu etkiler.
- GPS düğümleri, park cebi koordinatları ve yönleri harita bilgisidir. Kendi konum, baş açısı ve hızımız Unity fiziğinden ideal ölçüm olarak gelir.
- RangeScan tek yatay düzlemde 0,74 m yükseklikte, 72 m menzilli 720 ışınla 360° tarar. Varsayılan 20 ms fizik adımında yaklaşık 16,7 Hz çalışır. Her ışının sadece ilk dönüş mesafesi kullanılır. Hedef hız tahmini mesafe değişiminden ve kendi hızımızdan yapılır. Araç sınıfı, diğer aracın hızı veya koordinatları sensörden okunmaz. Sensörün görüş hattı kapalıysa boşluk varsayılmaz.
- Aynı tarama park girişini ve seçili cebin açık kalıp kalmadığını izler. Cebin dokuz noktasından en az sekizine görüş gerekir. Manevrada yörünge boyunca engel kontrol edilir. Veri akışı kesilirse yerel fren etkinleşir.
- Tek katmanlı tarama alçak ve yüksek engelleri kaçırabilir. Işınlar fizik çarpışma yüzeyleriyle etkileşir. Çarpışma yüzeyi olmayan dekorlar algılanmaz. Kamera ve LiDAR işlevsel olarak kontrol seviyesinde birleşir. Kamera ile sınıflandırılmış çoklu nesne takibi veya gerçek HD harita servisi yoktur.

Güncel rapor docs/Testler.html. HTML, Harita.png ve CSV dosyalarını aynı klasörde tut. Testler için work/scenario.txt satırları sırasıyla south 60 Market, north 60 North, default 60 East ve default 60. CSV alanlarında gap=100 ön hedef yok, lead tahmini m/s, returns taramadaki dönüş sayısı, applied uygulanan km/sa, occupied o örnekte engel saptanan aday sayısıdır. Hedef park ise remaining GPS sonuna olan mesafedir ve sıfıra inmesi beklenmez.

## Ayrı test yolundaki trafik ve park
SampleScene içinde Play öncesinde car_9 nesnesini seç. SelfDriveCController bileşeninde Scenario listesini değiştir. Play, CPP/RunV2.cmd ve Calculate GPS sırasını izle. Senaryo değiştirmeden önce Play ve C++ sürecini kapat. Off şehir modunu kullanır. Diğer seçimler aynı sahnede yalnızca Play sırasında ayrı test yolu oluşturur. Traffic HUD seçeneği hızı, sürüş durumunu, ölçülen / istenen ön mesafeyi ve park hedefini gösterir.

| Scenario | Deneme |
|---|---|
| Stationary | Yolda duran araca yaklaş ve dur |
| StopGo | Öndeki araç kalkınca yeniden takip et |
| Follow | 21,6 km/sa hızla giden aracı takip et |
| HardBrake | Öndeki araç 8 m/s² ile yavaşlar |
| CutIn | Komşu şeritten daha yavaş araç öne geçer |
| Adjacent | Yan şeritteki duran araç geçilir |
| ParkFree | Üç boş cep arasından ilkini seç |
| ParkSecond | P1 dolu, P2 boş |
| ParkFull | Tüm cepler dolu, GPS hedefine devam et |
| ParkBlocked | Manevra başladıktan sonra seçili cep kapanır, frenle ve bekle |

Unity TrafficPilot, fiziğin her adımında yakın alanı direksiyon yönüyle, uzak alanı GPS yoluyla tarar. C++ şerit ve rota komutlarını üretmeye devam eder. Normal sürüşte Unity hedef hızı kısabilir ve acil fren yapabilir. Takip hedefi 3 metre + 1,65 saniye × hız (m/s). Duran araçlara yaklaşırken ayrıca mesafeye bağlı duruş profili kullanılır. Ön mesafe, çarpışma şekillerinden hesaplanan yaklaşık aralıktır. 100 değeri takip koridorunda araç yok demektir. Kendi NPC aracına fiziksel, tetikleyici olmayan Collider ekle. Hareketli araçları Rigidbody ile sür. V2Vehicle etiketi sürüş denetimi için gerekli değildir. Nesne tanıma görüntü modelinden bağımsızdır.

### Yeni park cebi tanımlama
Boş bir GameObject oluşturup V2ParkingBay ekle. Merkezi yol yüzeyinde park konumuna koy. Mavi yerel Z eksenini sürüş yönüne çevir. Lateral Offset, şerit merkezinden sağa doğru metre cinsinden mesafedir. Sol için negatif değer kullan. Referans cepler 6 × 2,6 m, yana kayma 3,6 m. Yaklaşma boyunca 15 m düz, sürülebilir zemin bırak. Sahneye yol ve çizgileri ayrıca yerleştir. Auto Park seçeneğini etkinleştir ve GPS hedefini cebin ilerisinde seç. Park senaryolarında bu ayar otomatiktir.

Park denetimi uygun cebi 42 m içinde arar. Girişte boşluk tekrar ölçülür. Manevrada yerel denetim direksiyon ve hızı devralır. Hız komutu en fazla 7,2 km/sa olur. C++ bağlantısı yine açık kalmalıdır. Park tamamlandığında veya giriş kapanırsa araç frenli kalır. Bu sürüm ileri girişli, yola paralel işaretli cepleri destekler. Dar aralıkta geri manevra, parktan çıkış ve gerçek yol işaretlerinden kendiliğinden park alanı bulma yoktur.


## Derleme ve test
CPP/BuildV2.cmd bu bilgisayardaki VS 2022, CMake, CUDA 8.6 mimarisi ve Downloads altındaki libtorch ile opencv dizinlerini kullanır. Model CPP/yolopv2.pt dosyasındadır. Kaynak dizini taşınırsa yeni bir build dizininde tekrar derle. Unity Library ve CPP/build üretilen dosyalardır.
Play kapalıyken CPP klasöründe python SmokeTest.py ile 4 IPC kontrolü çalışır. Unity batchmode testinin giriş noktası V2PlayTest.Run. Test kendi başlattığı C++ sürecini sonlandırıp bir saniye sonra sürüş komutunun eskidiğini, motor torkunun sıfır ve fren torkunun pozitif olduğunu denetler.

## İletişim
SelfDriveGate_V2 adlı mutex altında tüm yayınlar eşzamanlıdır. SelfDriveImageRAM_V2 iki adet 1280x720 RGB24 tampon taşır. Kare numarasının en düşük biti tamponu seçer.
SelfDriveControlRAM_V2 ilk 24 baytta float32 direksiyon, hedef km/h, X, Z, yaw derece, hız m/s içerir. Ardından dört 32 bit tamsayı gelir. 24 kare numarası, 28 yanıtlanan kare, 32 rota kimliği, 36 sürüm (2). Unity kamera zamanını yerel olarak saklar. 100 ms sonrasında hızlanma kesilir, 250 ms sonrasında fren uygulanır.
SelfDriveGPSRAM_V2 16008 bayttır. İki float32 (geçerli, adet) ve en fazla 1000 adet X, Z, dönüş açısı, kavşak işareti içerir. Rota kimliği değişince C++ rotayı yeniler. Eski sürümlerle bağlantı kurulmaz.


## Rota takibi
CPP/RouteGuide.hpp GPS noktalarını ara örneklerle birleştirir. Kavşakta giriş ve çıkış doğrultularına teğet kübik Bézier kullanılır. Pure Pursuit referansı arka dingildir. Sahnedeki dingil aralığı 2,034 m. GPS ana referanstır. Güvenilir çift şerit durumunda kamera yanal hedefi en çok 24 cm değiştirir. Kavşak dışında görüntüde yol kanıtı kaybolursa duruş istenir. Kavşakta GPS önceliklidir.
Düz yolda hedef hız üst sınırı 60 km/sa. C++ tarafında V2_SPEED_CAP ortam değişkeniyle 30–60 arasında daha düşük bir tamsayı sınırı verilebilir. Her güncellemede hedef, ölçülen hızın en fazla 5,5 km/sa üstüne çıkar. Planlayıcı virajlarda açının yol uzunluğuna oranını kullanır. Hız sınırını 2,35 m/s² yanal ivme varsayımıyla hesaplar. Pure Pursuit eğriliği de ikinci bir sınır sağlar. Kavşak hedefi 10 km/sa. Yaklaşma profili 1,65 m/s² ile geriye doğru hesaplanır ve 0,6 saniyelik tepki payı içerir. Bunlar komut sınırlarıdır, gerçek hız geçici olarak aşabilir.

Kamera 4–8 metrede beş noktadaki iki beyaz çizgiyi ayrıca denetler. Genişlik, kalınlık ve konum tutarlıysa ve GPS doğrultusuyla uyumluysa ikinci ölçüm kullanılır. Yol algısı tümüyle kaybolduğunda kavşak dışında duruş komutu korunur. ManualCController hız hatasını m/s cinsinden işler. PI katsayıları Kp 0,205 ve Ki 0,065. İntegral sınırları −0,07 ve 0,085. Komut zaman aşımı 250 ms.

## Tekrarlanabilir rota testi
Unity 2022.3.62f3 ile V2 projesi kapalıyken Unity.exe -batchmode -projectPath <Unity klasörü> -executeMethod V2RouteTest.Run -logFile <kayıt yolu> kullanılır. Grafik aygıtı gerekir. Test kendi C++ sürecini açar. Test giriş ve çıkış klasörü V2/../../work. İsteğe bağlı scenario.txt dosyasına tek satır olarak default 60, north 60, south 60 veya straight 60 yazılabilir. Sayı 30–60 arasında seçilebilir. Dosya yoksa varsayılan rota ve 60 km/sa kullanılır. Test drive.csv ve route.csv dosyalarını yeniler. Düzlük sadece test sırasında oluşturulur. V2PlayTest.Run ayrı bir bağlantı kaybı testidir.

Şehir entegrasyonundan önceki sonuçlar HizTestleri/Sonuclar.html dosyasındadır. Testler/Rota.html önceki 30 km/sa sürümünün karşılaştırmasıdır.

## Sınırlar
Sonuçlar SampleScene üzerindeki üç rota ve yapay bir düzlüğe aittir. Şehir rotaları aynı başlangıcı ve bazı ortak yol kesimlerini kullanır. GPS hattından sapma gerçek şerit sınırı ölçümü değildir. Kamera yüksekliği 1,06 m ve yatay ufuk varsayımları korunmuştur. Yeni trafik ve park koşuları şehir içinde yapıldı. Kamera tabanlı araç sınıflandırması, trafik ışığı ve yaya kararları modellenmiyor. Yalnız simülasyon içindir.

Trafik serisi için aynı V2RouteTest.Run girişi ve scenario.txt içinde şu tek satır kullanılabilir. Sonuçlar work/traffic.csv dosyasına yazılır. Sonrasında varsayılan koşu için default 60 değerini geri yükle.

`traffic 60 Stationary,HardBrake,StopGo,Follow,CutIn,Adjacent,ParkFree,ParkSecond,ParkFull,ParkBlocked`

