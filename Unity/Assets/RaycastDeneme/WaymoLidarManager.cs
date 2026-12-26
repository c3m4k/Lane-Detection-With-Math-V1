using UnityEngine;
using Unity.Collections;
using Unity.Jobs;

public class WaymoLidarManager : MonoBehaviour
{
    [Header("Referanslar")]
    [Tooltip("LiDAR ışınlarının çıkacağı boş nesne (Aracın üstündeki sensör)")]
    [SerializeField] private Transform lidarSensorObject;

    [Header("LiDAR Ayarları")]
    [SerializeField] private int rayCount = 1024;
    [SerializeField] private float maxDistance = 50f;
    [Tooltip("Işınların hangi katmandaki nesnelere çarpacağını seçin (Örn: Everything veya Default)")]
    [SerializeField] private LayerMask collisionLayer = ~0;

    // Önbelleğe alınmış yerel ışın yönleri
    private Vector3[] cachedLocalDirections;
    
    // Asenkron Job takibi için veriler
    private NativeArray<RaycastCommand> commands;
    private NativeArray<RaycastHit> results;
    private JobHandle jobHandle;
    private bool isJobRunning = false;

    // Çizim için verilerin fırlatıldığı andaki pozisyonlar
    private Vector3 frameOriginPosition;
    private Quaternion frameOriginRotation;

    private void Start()
    {
        if (lidarSensorObject == null)
        {
            Debug.LogError("Lütfen Lidar Sensor Object referansını Inspector'a atayın!");
            return;
        }

        // Bellekte asenkron fizik sorguları için alanları tahsis ediyoruz
        commands = new NativeArray<RaycastCommand>(rayCount, Allocator.Persistent);
        results = new NativeArray<RaycastHit>(rayCount, Allocator.Persistent);

        // 360 dereceye yayılan LiDAR halkasının yönlerini sadece 1 kere hesaplıyoruz
        cachedLocalDirections = new Vector3[rayCount];
        for (int i = 0; i < rayCount; i++)
        {
            float angle = (360f / rayCount) * i;
            cachedLocalDirections[i] = Quaternion.Euler(0, angle, 0) * Vector3.forward;
        }
    }

    private void Update()
    {
        if (lidarSensorObject == null) return;

        // 1. EĞER BİR ÖNCEKİ FRAME'DEKİ HESAPLAMA BİTTİYSE SONUÇLARI AL VE ÇİZ
        if (isJobRunning)
        {
            // Arka plandaki iş parçacıklarının (Worker Threads) bitmesini bekliyoruz (CPU'yu dondurmaz)
            jobHandle.Complete();
            isJobRunning = false;

            // Sonuçları ekrana jilet gibi çizdiriyoruz
            RenderLidarLines();
        }

        // 2. YENİ FRAME İÇİN ASENKRON IŞIN EMİRLERİNİ HAZIRLA
        frameOriginPosition = lidarSensorObject.position;
        frameOriginRotation = lidarSensorObject.rotation;

        QueryParameters queryParameters = new QueryParameters(collisionLayer, false, QueryTriggerInteraction.Ignore, false);

        for (int i = 0; i < rayCount; i++)
        {
            // Aracın o anki yönüne göre ışını döndür
            Vector3 worldDir = frameOriginRotation * cachedLocalDirections[i];
            
            // Fizik motoruna (PhysX) gönderilecek komutu hazırlıyoruz
            commands[i] = new RaycastCommand(frameOriginPosition, worldDir, queryParameters, maxDistance);
        }

        // 3. İŞLEMLERİ İŞLEMCİNİN TÜM ÇEKİRDEKLERİNE DAĞITARAK TETİKLE
        // minCommandsPerJob parametresi 64 olarak ayarlandı (Optimum yük dağılımı)
        jobHandle = RaycastCommand.ScheduleBatch(commands, results, 64, default(JobHandle));
        isJobRunning = true;
    }

    private void RenderLidarLines()
    {
        Vector3 origin = frameOriginPosition;
        Quaternion launchRot = frameOriginRotation;

        for (int i = 0; i < rayCount; i++)
        {
            RaycastHit hit = results[i];
            Vector3 worldDir = launchRot * cachedLocalDirections[i];

            // Eğer collider null değilse ışın gerçek bir yüzeye çarpmıştır!
            if (hit.collider != null)
            {
                // Tam çarptığı poligon yüzeyine kadar YEŞİL çizgi çek
                Debug.DrawLine(origin, hit.point, Color.green);
            }
            else
            {
                // Iska geçtiyse maksimum menzile kadar KIRMIZI çizgi çek
                Debug.DrawLine(origin, origin + worldDir * maxDistance, Color.red);
            }
        }
    }

    private void OnDestroy()
    {
        // Bellek sızıntısını (Memory Leak) önlemek için NativeArray'leri serbest bırakıyoruz
        if (isJobRunning)
        {
            jobHandle.Complete();
        }

        if (commands.IsCreated) commands.Dispose();
        if (results.IsCreated) results.Dispose();
    }
}
