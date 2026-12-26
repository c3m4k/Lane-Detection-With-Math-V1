#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;

public class WaypointPlacer : EditorWindow
{
    private bool isPlacementMode = false;
    private GPSNode lastNode = null;
    private Transform parentObject = null; // Noktaların toplanacağı obje

    [MenuItem("Tools/Gelişmiş Waypoint Yerleştirici")]
    public static void ShowWindow()
    {
        GetWindow<WaypointPlacer>("GPS Araçları");
    }

    private void OnGUI()
    {
        GUILayout.Label("GPS Rota Oluşturucu", EditorStyles.boldLabel);
        
        // Parent Obje Seçimi
        parentObject = (Transform)EditorGUILayout.ObjectField("Noktaları Şurada Topla:", parentObject, typeof(Transform), true);
        if (parentObject == null)
        {
            EditorGUILayout.HelpBox("Lütfen noktaların içine atılacağı bir obje seçin (Örn: 'GPS_Nodes' adında boş bir obje).", MessageType.Warning);
        }

        EditorGUILayout.Space();
        
        isPlacementMode = GUILayout.Toggle(isPlacementMode, "Yerleştirme Modunu Aktif Et", "Button", GUILayout.Height(30));
        
        EditorGUILayout.Space();

        // Şu anki aktif nokta
        lastNode = (GPSNode)EditorGUILayout.ObjectField("Şu Anki Bağlantı Noktası:", lastNode, typeof(GPSNode), true);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Zinciri Kır (Boşluğa Başla)", GUILayout.Height(25)))
        {
            lastNode = null;
        }

        // Kavşak yapmak için kolay buton
        if (GUILayout.Button("Bu Noktayı Kavşak Yap", GUILayout.Height(25)))
        {
            // Kullanıcı bu butona basarsa, bir sonraki CTRL+Tık işleminden sonra 
            // 'lastNode' değişmez. Böylece aynı noktadan yeni dallar çıkartabilir.
            Selection.activeGameObject = lastNode != null ? lastNode.gameObject : null;
        }
        GUILayout.EndHorizontal();

        EditorGUILayout.HelpBox("Kullanım:\nMod aktifken Scene ekranında CTRL + SOL TIK yaparak nokta ekleyin.\n\nKavşak Yapmak İçin:\n1. Kavşak noktasını seçin (veya üstteki 'Şu Anki' kutusuna sürükleyin).\n2. Diğer yollara CTRL+Tık ile devam edin.", MessageType.Info);
    }

    private void OnEnable() { SceneView.duringSceneGui += OnSceneGUI; }
    private void OnDisable() { SceneView.duringSceneGui -= OnSceneGUI; }

    private void OnSceneGUI(SceneView sceneView)
    {
        if (!isPlacementMode || parentObject == null) return;

        Event e = Event.current;

        // Sahnedeki herhangi bir GPSNode'a Shift + Sol tık ile kolayca geri dönebilme (Hızlı kavşak seçimi için)
        if (e.shift && e.type == EventType.MouseDown && e.button == 0)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                GPSNode clickedNode = hit.collider != null ? hit.collider.GetComponent<GPSNode>() : null;
                if(clickedNode == null && hit.collider != null && hit.collider.transform.parent != null)
                     clickedNode = hit.collider.GetComponentInParent<GPSNode>();

                if (clickedNode != null)
                {
                    lastNode = clickedNode;
                    Selection.activeGameObject = clickedNode.gameObject;
                    Repaint(); // Pencereyi güncelle
                    e.Use();
                    return;
                }
            }
        }

        // CTRL basılı ve Sol Fare Tuşuna tıklandıysa (Yeni Nokta Ekleme)
        if (e.control && e.type == EventType.MouseDown && e.button == 0)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                CreateWaypoint(hit.point);
                e.Use(); 
            }
        }
    }

    private void CreateWaypoint(Vector3 position)
    {
        GameObject waypointObj = new GameObject("Node_" + System.Guid.NewGuid().ToString().Substring(0, 4));
        waypointObj.transform.position = position;
        
        // 1. İstenen özelliğin eklenmesi: Obje seçilen Parent'ın altına gitsin
        if (parentObject != null)
        {
            waypointObj.transform.SetParent(parentObject);
        }

        // Noktayı sahneden rahat seçebilmek için bir Collider ekleyelim (Shift+Tık mekaniği için)
        SphereCollider col = waypointObj.AddComponent<SphereCollider>();
        col.radius = 1f;
        col.isTrigger = true; // Fizik motorunu meşgul etmesin

        GPSNode newNode = waypointObj.AddComponent<GPSNode>();

        if (lastNode != null)
        {
            if (lastNode.nextNodes == null) lastNode.nextNodes = new List<GPSNode>();
            
            // Eğer aynı düğümü iki kere bağlamaya çalışıyorsa engelle
            if (!lastNode.nextNodes.Contains(newNode))
            {
                lastNode.nextNodes.Add(newNode);
                EditorUtility.SetDirty(lastNode);
            }
        }

        Undo.RegisterCreatedObjectUndo(waypointObj, "Waypoint Ekle");

        lastNode = newNode;
        Selection.activeGameObject = waypointObj;
        Repaint(); // Editör penceresindeki 'Şu Anki Bağlantı Noktası' yazısını anında güncelle
    }
}
#endif
