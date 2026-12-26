using UnityEngine;
using UnityEngine.UI;
using System.IO.MemoryMappedFiles;
using System.Collections.Generic;
using System;

[DefaultExecutionOrder(-30)]
public class SelfDriveCController : MonoBehaviour
{
    [Header("UI ve GÃ¶rsel Ayarlar")]
    public RawImage targetImage;            // DÃ¶ndÃ¼rmek istediÄŸiniz RawImage
    public float smoothTime = 0.2f;         // YumuÅŸak geÃ§iÅŸ sÃ¼resi (KÃ¼Ã§Ã¼k deÄŸer = Daha hÄ±zlÄ±)
    private float currentVelocity;          // SmoothDamp iÃ§in hÄ±z referansÄ±
    private float currentAngle;

    [Header("Direksiyon YumuÅŸatma AyarlarÄ±")]
    [Range(0.01f, 0.5f)]
    public float steeringSmoothTime = 0.1f; // Direksiyon tepki sÃ¼resi / gecikmesi
    private float currentSteering = 0f;
    private float steeringVelocity = 0f;

    [Header("Kamera ve Bellek AyarlarÄ±")]
    public Camera cameraToCapture;
    public int imageWidth = 1280;
    public int imageHeight = 720;

    private RenderTexture renderTexture;
    private Texture2D texture2D;

    private MemoryMappedFile imageMmf;
    private MemoryMappedViewAccessor imageAccessor;
    private const string IMAGE_SHM_NAME = "SelfDriveImageRAM_V2";

    private MemoryMappedFile controlMmf;
    private MemoryMappedViewAccessor controlAccessor;
    private const string CONTROL_SHM_NAME = "SelfDriveControlRAM_V2";
    private const int OFFSET_STEERING = 0;
    private const int OFFSET_TARGET_KMH = 4;
    private const int OFFSET_LOCATION = 8;
    private const int OFFSET_ROTATION = 16;
    private const int OFFSET_SPEEDMS = 20;

    private MemoryMappedFile gpsMmf;
    private MemoryMappedViewAccessor gpsAccessor;
    private const string GPS_SHM_NAME = "SelfDriveGPSRAM_V2";
    private const int OFFSET_GPSLEN = 0;
    private const int OFFSET_GPSDATA = 8;
    private const int MAX_GPS_BUFFER_SIZE = 16008;

    private int frameSize;

    [Header("AraÃ§ ve Tekerlek AyarlarÄ±")]
    public WheelCollider ColFL;
    public WheelCollider ColFR;
    public WheelCollider ColRL;
    public WheelCollider ColRR;

    public GameObject FL;
    public GameObject FR;
    public GameObject RL;
    public GameObject RR;

    public float maxAngle = 45f;
    public float maxPower = 500f;

    public Vector3 GPS_DestinationPosition;

    private Rigidbody rb;
    private ManualCController manualCController;

    System.Threading.Mutex gate;
    byte[] pixels;
    int frame, epoch;
    bool busy, asyncEnabled;
    readonly double[] captureTimes = new double[256];
    float desiredSteering;
    double nextCapture;
    const int FrameId=24, ResponseId=28, RouteId=32, Version=36;

    bool Enter(int timeout)
    {
        try { return gate.WaitOne(timeout); }
        catch (System.Threading.AbandonedMutexException) { return true; }
    }

    [Header("V2 Traffic")]
    public TrafficScenario scenario;
    public GameObject trafficModel;
    public bool autoPark;
    public GameObject streetTree,streetBench;
    public bool cityEnabled=true;
    public CityZone parkingZone;
    [Range(0,10)] public int cityCarCount=6;
    public CityNetwork City {get;private set;}
    public bool trafficHUD=true;
    public TrafficDemo Demo {get;private set;}
    public TrafficPilot Pilot {get;private set;}

    void Start()
    {
        imageWidth=1280; imageHeight=720;
        gate=new System.Threading.Mutex(false,"SelfDriveGate_V2");
        asyncEnabled=SystemInfo.supportsAsyncGPUReadback;
        frameSize = imageWidth * imageHeight * 3;
        renderTexture = new RenderTexture(imageWidth, imageHeight, 24);
        texture2D = new Texture2D(imageWidth, imageHeight, TextureFormat.RGB24, false);

        // GÃ¶rÃ¼ntÃ¼ belleÄŸi - sadece yazma
        imageMmf = MemoryMappedFile.CreateOrOpen(IMAGE_SHM_NAME, 2 * frameSize);
        imageAccessor = imageMmf.CreateViewAccessor();

        // Kontrol belleÄŸi - okuma ve yazma
        controlMmf = MemoryMappedFile.CreateOrOpen(CONTROL_SHM_NAME, 40);
        controlAccessor = controlMmf.CreateViewAccessor();

        // gpsMmf baÄŸlandÄ± ve tampon boyutu artÄ±rÄ±ldÄ±
        gpsMmf = MemoryMappedFile.CreateOrOpen(GPS_SHM_NAME, MAX_GPS_BUFFER_SIZE);
        gpsAccessor = gpsMmf.CreateViewAccessor();
        
        rb = GetComponent<Rigidbody>();
        manualCController = GetComponent<ManualCController>();
        Pilot=new TrafficPilot(this,rb);
        manualCController.pilot=Pilot;
        pixels=new byte[frameSize];
        if(!Enter(500)) { enabled=false; return; }
        try {
            controlAccessor.WriteArray(0,new byte[40],0,40);
            gpsAccessor.Write(0,0f);
            controlAccessor.Write(Version,2);
            epoch=Guid.NewGuid().GetHashCode() & 0x3fffffff;
            if(scenario!=TrafficScenario.Off) StartDemo(scenario);
            else if(cityEnabled)City=new CityNetwork(this);
        } finally { gate.ReleaseMutex(); }
    }

    void OnDestroy()
    {
        gate?.Dispose();
        imageAccessor?.Dispose();
        imageMmf?.Dispose();
        controlAccessor?.Dispose();
        controlMmf?.Dispose();
        gpsAccessor?.Dispose();
        gpsMmf?.Dispose();
        Destroy(renderTexture);
        Destroy(texture2D);
    }

    void OnDisable()
    {
        if(manualCController) manualCController.StopNow();
        desiredSteering=0;
    }

    void FixedUpdate()
    {
        City?.Step();
        Demo?.Step();
        if(Pilot!=null) Pilot.Step(desiredSteering,manualCController);
        float aim=Pilot==null?desiredSteering:Pilot.Steering;
        currentSteering=Mathf.SmoothDamp(currentSteering,aim,ref steeringVelocity,steeringSmoothTime);
        ColFL.steerAngle=ColFR.steerAngle=currentSteering*maxAngle;
    }

    void Update()
    {
        double now=Time.realtimeSinceStartupAsDouble;
        if(Enter(0)) {
            try {
                int ack=controlAccessor.ReadInt32(ResponseId);
                if(ack>0 && ack<=frame && frame-ack<256) {
                    float steer=controlAccessor.ReadSingle(OFFSET_STEERING);
                    float speed=controlAccessor.ReadSingle(OFFSET_TARGET_KMH);
                    double stamp=captureTimes[ack&255];
                    if(now-stamp<0.25 && Mathf.Abs(steer)<=1 && speed>=0 && speed<=60) {
                        desiredSteering=steer;
                        manualCController.Accept(speed,stamp);
                    } else manualCController.StopNow();
                } else manualCController.StopNow();
            } finally { gate.ReleaseMutex(); }
        }
        if(manualCController.Stale) desiredSteering=0;
        currentAngle=Mathf.SmoothDampAngle(currentAngle,-currentSteering*maxAngle*15,ref currentVelocity,smoothTime);
        if(targetImage) targetImage.rectTransform.rotation=Quaternion.Euler(0,0,currentAngle);
        VirtualWheels();
        if(busy || now<nextCapture) return;
        nextCapture=now+1.0/60;
        var previous=RenderTexture.active;
        var target=cameraToCapture.targetTexture;
        Vector3 pos=transform.position;
        float yaw=transform.eulerAngles.y, speedMS=rb.velocity.magnitude;
        int generation=epoch;
        try {
            cameraToCapture.targetTexture=renderTexture;
            cameraToCapture.Render();
            if(asyncEnabled) {
                busy=true;
                UnityEngine.Rendering.AsyncGPUReadback.Request(renderTexture,0,TextureFormat.RGB24,request=>{
                    if(!this) return;
                    busy=false;
                    if(request.hasError){ asyncEnabled=false; return; }
                    if(!isActiveAndEnabled || generation!=epoch) return;
                    request.GetData<byte>().CopyTo(pixels);
                    Publish(now,pos,yaw,speedMS);
                });
            } else {
                RenderTexture.active=renderTexture;
                texture2D.ReadPixels(new Rect(0,0,imageWidth,imageHeight),0,0,false);
                texture2D.GetRawTextureData<byte>().CopyTo(pixels);
                Publish(now,pos,yaw,speedMS);
            }
        } finally {
            cameraToCapture.targetTexture=target;
            RenderTexture.active=previous;
        }
    }

    void Publish(double stamp,Vector3 pos,float yaw,float speed)
    {
        if(!Enter(0)) return;
        try {
            frame=frame==int.MaxValue ? 1 : frame+1;
            imageAccessor.WriteArray((frame&1)*frameSize,pixels,0,frameSize);
            controlAccessor.Write(OFFSET_LOCATION,pos.x);
            controlAccessor.Write(OFFSET_LOCATION+4,pos.z);
            controlAccessor.Write(OFFSET_ROTATION,yaw);
            controlAccessor.Write(OFFSET_SPEEDMS,speed);
            captureTimes[frame&255]=stamp;
            controlAccessor.Write(FrameId,frame);
        } finally { gate.ReleaseMutex(); }
    }

    public int Contacts {get;private set;}
    void OnCollisionEnter(Collision hit){Contacts++;}
    public void StartDemo(TrafficScenario choice){
        Contacts=0;
        Demo?.Close();
        scenario=choice;
        autoPark=choice>=TrafficScenario.ParkFree;
        Demo=new TrafficDemo(this,choice);
        currentSteering=steeringVelocity=desiredSteering=0;
        manualCController.StopNow();
        Pilot.Reset();
    }

    void OnGUI(){
        if(!trafficHUD || Pilot==null || Application.isBatchMode) return;
        string range=Pilot.Gap<80 ? $"  {Pilot.Gap:F1} m / {Pilot.Wanted:F1} m" : "";
        GUI.Box(new Rect(14,14,470,54),$"{Pilot.Mode}{range}   |   {rb.velocity.magnitude*3.6f:F1} km/h\n{Pilot.ParkingStatus}   |   LiDAR {Pilot.Returns}");
    }

    public void Calculate_GPS()
    {
        if(!Application.isPlaying || gate==null) return;
        Pilot.Reset();
        var points=CalculateRouteArray(transform,GPS_DestinationPosition);
        Pilot.SetRoute(points);
        City?.StartTraffic();
        manualCController.StopNow();
        desiredSteering=0;
        if(!Enter(500)){ enabled=false; Debug.LogError("V2 mutex timeout"); return; }
        try {
            controlAccessor.Write(ResponseId,0);
            controlAccessor.Write(FrameId,0);
            controlAccessor.Write(RouteId,++epoch);
            gpsAccessor.Write(OFFSET_GPSLEN,0f);
            if(points==null || points.Length==0 || points.Length>1000){
                Debug.LogError("V2: GPS rota uzunlugu 1-1000 olmali."); return;
            }
            float[] flat=new float[4*points.Length];
            for(int i=0;i<points.Length;i++) Array.Copy(points[i],0,flat,i*4,4);
            gpsAccessor.WriteArray(OFFSET_GPSDATA,flat,0,flat.Length);
            gpsAccessor.Write(4,(float)points.Length);
            gpsAccessor.Write(OFFSET_GPSLEN,1f);
            Debug.Log("V2 GPS: "+points.Length);
        } finally { gate.ReleaseMutex(); }
    }

    public static float[][] CalculateRouteArray(Transform vehicleTransform, Vector3 targetPosition)
    {
        GPSNode startNode = GetBestStartingNode(vehicleTransform);
        GPSNode targetNode = GetClosestNodeToPosition(targetPosition);

        if (startNode == null || targetNode == null) return new float[0][];

        List<GPSNode> path = AStarSearch(startNode, targetNode);
        if (path == null || path.Count == 0) return new float[0][];

        float[][] routeArray = new float[path.Count][];

        for (int i = 0; i < path.Count; i++)
        {
            GPSNode currentNode = path[i];
            Vector3 pos = currentNode.transform.position;

            float x = pos.x;
            float y = pos.z; // 3D haritada zemin Z eksenidir
            
            float direction = 0f;
            if (i > 0 && i < path.Count - 1)
            {
                Vector3 inDir = (currentNode.transform.position - path[i - 1].transform.position).normalized;
                Vector3 outDir = (path[i + 1].transform.position - currentNode.transform.position).normalized;
                direction = Vector3.SignedAngle(inDir, outDir, Vector3.up);
            }

            float laneOrJunction = (currentNode.nextNodes != null && currentNode.nextNodes.Count > 1) ? 1f : 0f;

            routeArray[i] = new float[] { x, y, direction, laneOrJunction };
        }

        return routeArray;
    }

    private static GPSNode GetBestStartingNode(Transform car)
    {
        GPSNode[] allNodes = UnityEngine.Object.FindObjectsOfType<GPSNode>();
        GPSNode bestNode = null;
        float minDist = float.MaxValue;

        foreach (GPSNode node in allNodes)
        {
            float dist = Vector3.Distance(car.position, node.transform.position);
            if (dist < minDist && dist < 25f)
            {
                if (node.nextNodes != null && node.nextNodes.Count > 0 && node.nextNodes[0] != null)
                {
                    Vector3 nodeDir = (node.nextNodes[0].transform.position - node.transform.position).normalized;
                    if (Vector3.Dot(car.forward, nodeDir) > 0.2f)
                    {
                        minDist = dist;
                        bestNode = node;
                    }
                }
            }
        }
        return bestNode ?? GetClosestNodeToPosition(car.position);
    }

    private static GPSNode GetClosestNodeToPosition(Vector3 pos)
    {
        GPSNode[] allNodes = UnityEngine.Object.FindObjectsOfType<GPSNode>();
        GPSNode closest = null;
        float minDist = float.MaxValue;
        foreach (GPSNode node in allNodes)
        {
            float dist = Vector3.Distance(pos, node.transform.position);
            if (dist < minDist) { minDist = dist; closest = node; }
        }
        return closest;
    }

    private static List<GPSNode> AStarSearch(GPSNode start, GPSNode target)
    {
        List<GPSNode> openSet = new List<GPSNode> { start };
        HashSet<GPSNode> closedSet = new HashSet<GPSNode>();
        Dictionary<GPSNode, float> gCost = new Dictionary<GPSNode, float> { [start] = 0 };
        Dictionary<GPSNode, float> fCost = new Dictionary<GPSNode, float> { [start] = Vector3.Distance(start.transform.position, target.transform.position) };
        Dictionary<GPSNode, GPSNode> parentMap = new Dictionary<GPSNode, GPSNode>();

        while (openSet.Count > 0)
        {
            GPSNode current = openSet[0];
            for (int i = 1; i < openSet.Count; i++)
            {
                if (fCost[openSet[i]] < fCost[current]) current = openSet[i];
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
                    if (!openSet.Contains(neighbor)) openSet.Add(neighbor);
                }
            }
        }
        return null;
    }

    void VirtualWheels()
    {
        Vector3 pos;
        Quaternion rot;

        ColFL.GetWorldPose(out pos, out rot);
        FL.transform.position = pos; FL.transform.rotation = rot;

        ColFR.GetWorldPose(out pos, out rot);
        FR.transform.position = pos; FR.transform.rotation = rot;

        ColRL.GetWorldPose(out pos, out rot);
        RL.transform.position = pos; RL.transform.rotation = rot;

        ColRR.GetWorldPose(out pos, out rot);
        RR.transform.position = pos; RR.transform.rotation = rot;
    }
}