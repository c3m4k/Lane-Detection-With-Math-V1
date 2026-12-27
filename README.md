![Lane Detection With Math V1 — şehir içinde otonom sürüş simülasyonu](docs/kapak.svg)

# Lane Detection With Math V1

**[Cem Niyazi Akkaş](https://github.com/c3m4k)** tarafından geliştirilen [Lane Detection With Math V1](https://c3m4k.github.io/Lane-Detection-With-Math-V1/), Unity ve C++ tabanlı bir otonom sürüş simülasyonudur.

[![Lisans · Atıf ve ticari olmayan kullanım](docs/lisans.svg)](LICENSE) · [Ticari izin iste](https://github.com/c3m4k/Lane-Detection-With-Math-V1/issues/new?template=ticari-izin.md)

**Unity’de bir hedef seç, aracın oraya nasıl gittiğini izle.** Sistem, yönlü bir yol haritasında rota hesaplar, ön kamerayla şeridi izler ve sanal LiDAR ile önündeki boşluğu ölçer. Otomatik park açıksa güzergâh üzerindeki uygun bir cebe girip durabilir.

[Canlı site](https://c3m4k.github.io/Lane-Detection-With-Math-V1/) · [Teknik rehber](https://c3m4k.github.io/Lane-Detection-With-Math-V1/rehber.html) · [Mimari](docs/Mimari.svg) · [Bağımlılıklar](DEPENDENCIES.md)

> Bu proje bir simülasyon çalışmasıdır. Araç konumu, yönü ve hızı Unity fiziğinden gelir. Gerçek araç üzerinde doğrulanmamıştır.

## Şerit merkezi nasıl hesaplanıyor?

YOLOPv2 şerit maskesini üretir. C++ iki şerit sınırından bir merkez adayı hesaplar ve görüntüdeki konumu metreye dönüştürür. Güvenilir şerit takibinde rota ile şerit merkezi arasındaki farkın %24’ü uygulanır. Düzeltme ±24 cm ile sınırlıdır. Pure Pursuit bu hedefi direksiyon açısına çevirir.

## Bir sürüşte neler oluyor?

| Adım | Nasıl çalışıyor? | Kaynak |
|---|---|---|
| Rota | A* yol düğümlerini birleştirir. C++ kavşak geçişlerini Bézier eğrileriyle yumuşatır. | [Unity](Unity/Assets/SelfDriveCController.cs) · [RouteGuide](CPP/RouteGuide.hpp) |
| Görüş | YOLOPv2 sürülebilir alan ve şerit maskeleri üretir. Güvenilir çizgiler rota hedefini düzeltir. | [main.cpp](CPP/main.cpp) · [LaneFit](CPP/LaneFit.hpp) |
| İletişim | Bellekteki iki görüntü tamponu, rota ve kontrol alanları kare numarasıyla eşleşir. | [ControlBus](CPP/ControlBus.hpp) |
| Trafik | 360° taramadaki 720 ışın 72 m’ye kadar ilk yansımayı ölçer. Ön mesafenin değişimi takip ve fren kararına girer. | [RangeScan](Unity/Assets/RangeScan.cs) · [TrafficPilot](Unity/Assets/TrafficPilot.cs) |
| Kontrol | Pure Pursuit direksiyon açısını, PI denetleyicisi motor ve fren torkunu hesaplar. Düzlükte hedef en çok 60 km/sa, kavşakta en çok 10 km/sa olur. | [ManualCController](Unity/Assets/ManualCController.cs) |
| Park | Araç işaretli ceplerin görüş hattını ve giriş yolunu kontrol eder. Uygun cebe ileri manevrayla girer. | [ParkingBay](Unity/Assets/ParkingBay.cs) · [CityNetwork](Unity/Assets/CityNetwork.cs) |

<details>
<summary><strong>Unity ve C++ arasındaki veri akışını göster</strong></summary>

![Kamera ve rota C++ tarafına gider. LiDAR ölçümleri Unity’deki trafik denetleyicisine girer.](docs/Mimari.svg)

</details>

## İlk sürüş

**Ön koşul** · Model ağırlıkları ve üçüncü taraf Unity varlıkları ayrı edinilir. [Bağımlılık listesine ve kurulum notlarına bak](DEPENDENCIES.md).

Windows üzerinde **Unity 2022.3.62f3**, Visual Studio 2022 C++ araçları, CMake, OpenCV ve LibTorch kullanılır.

1. TorchScript modelini `CPP/yolopv2.pt` konumuna yerleştir. [Derleme betiğindeki](CPP/Build.cmd) OpenCV ve LibTorch yollarını ve CUDA mimarisini kontrol et. Varsayılan mimari 8.6'dır. [Başlatıcıdaki](CPP/Run.cmd) OpenCV DLL yolu da kurulumla eşleşmelidir.
2. Proje kökünde `CPP\Build.cmd` çalıştır. Bu adım ilk kurulumda, C++ kodu değiştiğinde veya proje taşındığında gerekir.
3. Unity Hub ile `Unity` klasörünü aç. [SampleScene](Unity/Assets/Scenes/SampleScene.unity) içinde `car_9 → SelfDriveCController` bileşenini seç.
4. **City Enabled = açık**, **Auto Park = kapalı** ayarla. GPS hedefi olarak X = 70,7, Y = 0, Z = 195,5 gir.
5. **Play** düğmesine bas, `CPP\Run.cmd` çalıştır ve model yüklenince **Calculate GPS** seç.

**Park denemesi** için Play öncesinde Auto Park seçeneğini aç ve Parking Zone değerini East yap. Aynı GPS hedefiyle araç East P2’ye park edebilir. Park tamamlandığında sürüş o cepte biter.

## Kayıtlı şehir sürüşleri

![Unity şehir haritasının merkez bölgesi](docs/Harita.png)

| Kayıt | Sürüş | Durma noktası | Ana araç teması |
|---|---:|---|---:|
| Doğu | 272,0 m | East P2 | 0 |
| Pazar | 156,5 m | Market P2 | 0 |
| Kuzey | 167,1 m | North P1 | 0 |
| Şehir rotası | 366,0 m | GPS hedefi | 0 |

Bu kayıtlar önceki dört simülasyon koşusundan alınmıştır. [Sürüşleri haritada izle](https://c3m4k.github.io/Lane-Detection-With-Math-V1/#kayit).

## Kapsam ve sınırlar

- Kamera kutuları görüntülenir. Takip ve acil fren kararları mesafe ölçümüne dayanır.
- Tek yatay LiDAR düzlemi bazı alçak veya yüksek engelleri kaçırabilir.
- Şehir trafiği önceden belirlenmiş bir çevrim izler. Trafik ışığına göre karar verme, yaya davranışı, geri park ve otomatik parktan çıkış desteklenmez.


## Lisans

© 2026 Cem Niyazi Akkaş (@c3m4k). [Atıf ve Ticari Olmayan Kullanım Lisansı](LICENSE) geçerlidir.

**Ticari olmayan kullanım** için aşağıdaki atfı projenizde veya yayınınızda görünür biçimde belirtin. Dağıtılan kopyalara lisansı ekleyin ve yaptığınız değişiklikleri işaretleyin.

> Lane Detection With Math V1 — Cem Niyazi Akkaş (@c3m4k)
>
> https://github.com/c3m4k/Lane-Detection-With-Math-V1

**Ticari kullanım** için önceden açık yazılı onay gerekir. [İzin talebi oluşturun](https://github.com/c3m4k/Lane-Detection-With-Math-V1/issues/new?template=ticari-izin.md) ve onayı bekleyin. Bu form herkese açıktır. Üçüncü taraf bileşenlerin lisansları ayrıca geçerlidir.

**English** · Non-commercial use requires credit to Cem Niyazi Akkaş (@c3m4k) and a link to this repository. Include the license when distributing copies and identify modifications. Commercial use requires prior written permission. [Request permission](https://github.com/c3m4k/Lane-Detection-With-Math-V1/issues/new?template=ticari-izin.md). See [LICENSE](LICENSE) for the full terms.
