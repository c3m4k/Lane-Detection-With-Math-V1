# Sahneyi yeniden kurma

Bu depo Lane Detection With Math V1 uygulama kodunu, sahne tanımını, proje ayarlarını ve siteyi içerir. Unity Asset Store paketleri ve TorchScript ağırlıkları ayrı edinilir. Simülasyonu çalıştırmadan önce aşağıdaki başvuruları tamamla. Belgeler ve kayıtlı sürüşler bu bağımlılıklar olmadan açılır.

## Görüntü modeli

C++ kodu YOLOPv2 TorchScript dosyasını `CPP/yolopv2.pt` konumundan okur. Yerel denemelerde kullanılan dosyanın SHA-256 özeti `f2a8c8374203ae3e67ff9c184e931f763957de92a993b23269e4e721627f1f8c`. Model dağıtımını ve lisansını [YOLOPv2 projesinden](https://github.com/CAIC-AD/YOLOPv2) kontrol et.

## Unity varlıkları

Sahnenin doğrudan başvurduğu harici proje varlıkları aşağıda listelenir. Paketlerin lisanslı kopyalarını özgün .meta dosyalarıyla içe aktar. Alt bağımlılıklar için paketlerin tamamı gerekebilir. GUID değişirse eksik bağlantıları Inspector üzerinden tekrar kur. Unity Package Manager bağımlılıkları `Unity/Packages/manifest.json` içinde.

| Varlık | Sahnedeki GUID |
|---|---|
| `Unity/Assets/CityCarsPack/car_9/Materials/Glass Light.mat` | `fa0c2b7fe7b22fa47a7ab5b935392625` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Glass.mat` | `f6ad61d347f62604fad9d7e4cd8c5ab2` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Mat Body.mat` | `e4dec25c780e8ce4bb707013aac2b6be` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Mat Wheel 1.mat` | `ab576398f5cd9a345a83304a38bdc485` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Mat Wheel 2.mat` | `9e14a84efdcc0524893483deedb41523` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Textures 1.mat` | `946a97600bf8cb746a22d752195a6f6a` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Textures 2.mat` | `85f424c68ff7dfc4badd7b70ce6d2180` |
| `Unity/Assets/CityCarsPack/car_9/Materials/Textures wheel.mat` | `849b298a537e2e04b9125a664cda828e` |
| `Unity/Assets/CityCarsPack/car_9/car_9.FBX` | `316dc7a1600943a4a9232827fc58c5bd` |
| `Unity/Assets/CityCarsPack/car_9/prefab/car_9.prefab` | `1fa81430463ac1749aacf788a8f27dc6` |
| `Unity/Assets/LODRoad/Materials/road.mat` | `ffcc43c837268d94ba123d22977b87e8` |
| `Unity/Assets/LODRoad/Scripts/Spline.cs` | `f929a744d67c3a444b3abe059fd2ea0c` |
| `Unity/Assets/ModularLowpolyStreetsFree/FBX/Roads.fbx` | `8f631a0560592c44890f879375e84e52` |
| `Unity/Assets/ModularLowpolyStreetsFree/Materials/Roads/Border.mat` | `49658c6e81bdb5542adfcb43a4324d86` |
| `Unity/Assets/ModularLowpolyStreetsFree/Materials/Roads/Crossroads-1-lines-walk-2.mat` | `6e29508a3a906694a8ac20b7ddae7087` |
| `Unity/Assets/ModularLowpolyStreetsFree/Materials/Roads/Crossroads-1-lines-walk.mat` | `206d16026d8514549bfa91a62e6a7f5d` |
| `Unity/Assets/ModularLowpolyStreetsFree/Materials/Roads/Pavement.mat` | `ad9b23eb22f4c5d4eab51aaec94fda13` |
| `Unity/Assets/ModularLowpolyStreetsFree/Materials/Roads/Road-1-line.mat` | `b78fe0de0f0a3f64f8b4f76f3b06a45a` |
| `Unity/Assets/ModularLowpolyStreetsFree/Prefabs/Other/Bench_1.prefab` | `f3e46b4b7b1590a4c87983b3645c9a49` |
| `Unity/Assets/ModularLowpolyStreetsFree/Prefabs/Other/Pole1.prefab` | `8dd6e4c395c47934d96ec25c17ccbb58` |
| `Unity/Assets/ModularLowpolyStreetsFree/Prefabs/Other/Tree1.prefab` | `28a69432604101f4e8b2e93b7d82201d` |
| `Unity/Assets/ModularLowpolyStreetsFree/Prefabs/Roads/Crossroads_1_lines_2_walk.prefab` | `610857578956dd14086cc62aeb1c45e0` |
| `Unity/Assets/ModularLowpolyStreetsFree/Prefabs/Roads/Crossroads_1_lines_walk.prefab` | `566725c8dfb238f419a8e9342ffaab05` |
| `Unity/Assets/PedestrianSystem/Scripts/PedestrianSystemController.cs` | `919ebc1bfba99c3418e6a07db57dc2c2` |
| `Unity/Assets/PedestrianSystem/Scripts/PedestrianSystemNode.cs` | `da93009805813864fbd035100377aad4` |
| `Unity/Assets/UI_Stuff/steeringwheel.png` | `eeb782757a6e58e4cbc72d0759d227a6` |
| `Unity/Assets/npc_casual_set_00/Prefabs/npc_casual_set_00.prefab` | `00f8db70a549b7b46963a6d7484c0a8b` |
| `Unity/Assets/npc_casual_set_00/Prefabs/npc_csl_00_character_01f_01.prefab` | `b737903a0cefa1e4aa4c22e91c6ec5dd` |
| `Unity/Assets/npc_casual_set_00/Prefabs/npc_csl_00_character_01f_02.prefab` | `d34700a5f6d359546bc65c95236d3535` |
