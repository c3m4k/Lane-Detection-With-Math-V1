using System.Collections.Generic;
using UnityEngine;

public class GPSNavigationSystem : MonoBehaviour
{
    [Header("Referanslar")]
    public Transform vehicleTransform;

    [Header("Test Alanı (Editör İçin)")]
    public Vector3 testTargetCoordinates; // Editörden girilecek X, Y, Z koordinatı

    [Header("Hesaplanan Rota ve Sonuçlar")]
    public List<GPSNode> calculatedPath = new List<GPSNode>();
    [TextArea(5, 15)] public List<string> navigationLogs = new List<string>();

    // Unity Inspector menüsünden sağ tıklayıp testi çalıştırmak için
    [ContextMenu("Girilen Koordinatlara Rota Hesapla")]
    public void TestNavigationFromInspector()
    {
        NavigateToCoordinates(testTargetCoordinates);
    }

    /// <summary>
    /// Girilen Dünya Koordinatına (Vector3) göre pathfinder çalıştırır ve dönüşleri hesaplar.
    /// </summary>
    public List<GPSNode> NavigateToCoordinates(Vector3 targetPosition)
    {
        navigationLogs.Clear();

        if (vehicleTransform == null)
        {
            Debug.LogError("Lütfen araç (Vehicle Transform) referansını atayın!");
            return null;
        }

        // 1. Doğru Şeritteki Başlangıç ve Bitiş Noktalarını Bul
        GPSNode startNode = GetBestStartingNode(vehicleTransform);
        GPSNode targetNode = GetClosestNodeToPosition(targetPosition);

        if (startNode == null || targetNode == null)
        {
            Debug.LogError("Başlangıç veya hedef noktasına yakın bir Waypoint bulunamadı!");
            return null;
        }

        // 2. A* Algoritması ile Rota Bul
        calculatedPath = AStarSearch(startNode, targetNode);

        if (calculatedPath == null || calculatedPath.Count == 0)
        {
            Debug.LogWarning("Verilen koordinata ulaştıracak bir rota bulunamadı!");
            return null;
        }

        // 3. Waypoint'leri Tara, Kavşakları ve Dönüş Yönlerini Hesapla
        AnalyzeRouteInstructions(calculatedPath);

        // 4. Sonuçları Konsola Yazdır
        PrintNavigationSummary();

        return calculatedPath;
    }

    /// <summary>
    /// Rota üzerindeki düğümleri tarayarak kavşakları ve yönleri (Sağa/Sola/Düz) hesaplar.
    /// </summary>
    private void AnalyzeRouteInstructions(List<GPSNode> path)
    {
        navigationLogs.Add($"=== GPS ROTA HESABI BAŞLADI (Toplam Waypoint: {path.Count}) ===");

        for (int i = 0; i < path.Count; i++)
        {
            GPSNode currentNode = path[i];

            // Rota Başlangıcı
            if (i == 0)
            {
                navigationLogs.Add($"[BAŞLANGIÇ] {currentNode.name} noktasından rotaya girildi.");
                continue;
            }

            // Rota Bitişi
            if (i == path.Count - 1)
            {
                navigationLogs.Add($"[HEDEF] {currentNode.name} noktasında rotaya varıldı.");
                continue;
            }

            GPSNode prevNode = path[i - 1];
            GPSNode nextNode = path[i + 1];

            // Giriş ve çıkış vektörlerini hesapla
            Vector3 inDirection = (currentNode.transform.position - prevNode.transform.position).normalized;
            Vector3 outDirection = (nextNode.transform.position - currentNode.transform.position).normalized;

            // Y eksenine göre dönüş açısını hesapla (Pozitif = Sağa, Negatif = Sola)
            float turnAngle = Vector3.SignedAngle(inDirection, outDirection, Vector3.up);

            // Kavşak Kontrolü: Bir düğümden birden fazla çıkış varsa kavşaktır
            bool isJunction = currentNode.nextNodes != null && currentNode.nextNodes.Count > 1;

            // Açıyı metinsel yöne çevir
            string turnDirectionStr = GetTurnDirectionName(turnAngle);

            // Log formatlama
            if (isJunction)
            {
                navigationLogs.Add($"⚠️ [KAVŞAK BİLDİRİMİ] -> Düğüm: {currentNode.name} | Yol Sayısı: {currentNode.nextNodes.Count} | MANEVRA: {turnDirectionStr} ({turnAngle:F1}°)");
            }
            else if (turnDirectionStr != "DÜZ DEVAM ET")
            {
                navigationLogs.Add($"↪️ [VİRAJ] -> Düğüm: {currentNode.name} | MANEVRA: {turnDirectionStr} ({turnAngle:F1}°)");
            }
            else
            {
                navigationLogs.Add($"⬇️ [DÜZ YOL] -> Düğüm: {currentNode.name}");
            }
        }
    }

    private string GetTurnDirectionName(float angle)
    {
        // Derece aralıklarına göre yön belirleme
        if (angle > 20f && angle < 135f)
            return "SAĞA DÖNÜŞ";
        else if (angle < -20f && angle > -135f)
            return "SOLA DÖNÜŞ";
        else if (angle >= 135f || angle <= -135f)
            return "U TİPİ DÖNÜŞ (U-TURN)";
        else
            return "DÜZ DEVAM ET";
    }

    private void PrintNavigationSummary()
    {
        foreach (string log in navigationLogs)
        {
            Debug.Log(log);
        }
    }

    // --- A* ALGORİTMASI VE YARDIMCI METOTLAR ---
    private GPSNode GetBestStartingNode(Transform car)
    {
        GPSNode[] allNodes = FindObjectsOfType<GPSNode>();
        GPSNode bestNode = null;
        float minDistance = float.MaxValue;

        foreach (GPSNode node in allNodes)
        {
            float dist = Vector3.Distance(car.position, node.transform.position);
            if (dist < minDistance && dist < 25f)
            {
                if (node.nextNodes != null && node.nextNodes.Count > 0 && node.nextNodes[0] != null)
                {
                    Vector3 nodeDirection = (node.nextNodes[0].transform.position - node.transform.position).normalized;
                    float dot = Vector3.Dot(car.forward, nodeDirection);
                    if (dot > 0.2f)
                    {
                        minDistance = dist;
                        bestNode = node;
                    }
                }
            }
        }
        return bestNode ?? GetClosestNodeToPosition(car.position);
    }

    private GPSNode GetClosestNodeToPosition(Vector3 pos)
    {
        GPSNode[] allNodes = FindObjectsOfType<GPSNode>();
        GPSNode closest = null;
        float minDistance = float.MaxValue;

        foreach (GPSNode node in allNodes)
        {
            float dist = Vector3.Distance(pos, node.transform.position);
            if (dist < minDistance)
            {
                minDistance = dist;
                closest = node;
            }
        }
        return closest;
    }

    private List<GPSNode> AStarSearch(GPSNode start, GPSNode target)
    {
        List<GPSNode> openSet = new List<GPSNode> { start };
        HashSet<GPSNode> closedSet = new HashSet<GPSNode>();

        Dictionary<GPSNode, float> gCost = new Dictionary<GPSNode, float>();
        Dictionary<GPSNode, float> fCost = new Dictionary<GPSNode, float>();
        Dictionary<GPSNode, GPSNode> parentMap = new Dictionary<GPSNode, GPSNode>();

        gCost[start] = 0;
        fCost[start] = Vector3.Distance(start.transform.position, target.transform.position);

        while (openSet.Count > 0)
        {
            GPSNode current = openSet[0];
            for (int i = 1; i < openSet.Count; i++)
            {
                if (fCost[openSet[i]] < fCost[current])
                    current = openSet[i];
            }

            if (current == target)
            {
                List<GPSNode> path = new List<GPSNode>();
                GPSNode temp = target;
                while (temp != null)
                {
                    path.Add(temp);
                    parentMap.TryGetValue(temp, out temp);
                }
                path.Reverse();
                return path;
            }

            openSet.Remove(current);
            closedSet.Add(current);

            foreach (GPSNode neighbor in current.nextNodes)
            {
                if (neighbor == null || closedSet.Contains(neighbor)) continue;

                float tentativeGCost = gCost[current] + Vector3.Distance(current.transform.position, neighbor.transform.position);

                if (!openSet.Contains(neighbor) || tentativeGCost < (gCost.ContainsKey(neighbor) ? gCost[neighbor] : float.MaxValue))
                {
                    parentMap[neighbor] = current;
                    gCost[neighbor] = tentativeGCost;
                    fCost[neighbor] = gCost[neighbor] + Vector3.Distance(neighbor.transform.position, target.transform.position);

                    if (!openSet.Contains(neighbor))
                        openSet.Add(neighbor);
                }
            }
        }
        return null;
    }
}