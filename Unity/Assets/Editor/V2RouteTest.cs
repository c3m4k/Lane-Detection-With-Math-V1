using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using Debug=UnityEngine.Debug;

// Explicit batch-mode entry point only. Never starts a process during normal editing.
[InitializeOnLoad]
public static class V2RouteTest {
    const string Flag="V2.Route";
    static Process child;
    static double start;
    static bool launched,prepared;
    static string scenario="default";
    static int ceiling=60;
    static void Strip(string name,float y,float z,float height,float width,float shade,bool solid){
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);
        o.name=name;
        o.transform.position=new Vector3(190,y,z);
        o.transform.localScale=new Vector3(420,height,width);
        o.GetComponent<Collider>().enabled=solid;
        o.GetComponent<Renderer>().material.color=new Color(shade,shade,shade);
    }
    static string TestFolder => System.Environment.GetEnvironmentVariable("V2_TEST_DIR") ?? Path.Combine(Application.dataPath,"../../../../work");
    static void Survey(){
        var obj=new GameObject("Survey");
        var cam=obj.AddComponent<Camera>();
        cam.orthographic=true;cam.orthographicSize=45;
        obj.transform.SetPositionAndRotation(new Vector3(12,95,101),Quaternion.Euler(90,0,0));
        var rt=new RenderTexture(1440,810,24);
        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var img=new Texture2D(1440,810,TextureFormat.RGB24,false);
        img.ReadPixels(new Rect(0,0,1440,810),0,0);img.Apply();
        File.WriteAllBytes(Path.Combine(TestFolder,"city.png"),img.EncodeToPNG());
        RenderTexture.active=null;cam.targetTexture=null;Object.Destroy(obj);
    }
    static void Prepare(SelfDriveCController car){
        var folder=Path.GetFullPath(TestFolder);
        var file=Path.Combine(folder,"scenario.txt");
        if(!File.Exists(file)) return;
        var values=File.ReadAllText(file).Trim().Split(' ');
        scenario=values[0];
        ceiling=int.Parse(values[1]);
        if(scenario=="traffic"){
            tests=System.Array.ConvertAll(values[2].Split(','),x=>(TrafficScenario)System.Enum.Parse(typeof(TrafficScenario),x));
            car.StartDemo(tests[0]);
            return;
        }
        if(scenario=="survey"){
            Survey();EditorApplication.Exit(0);return;
        }
        if(scenario=="north" && values.Length>2)Survey();
        if(values.Length>2 && scenario!="traffic"){
            car.autoPark=true;
            car.parkingZone=(CityZone)System.Enum.Parse(typeof(CityZone),values[2]);
        }
        if(scenario=="north") car.GPS_DestinationPosition=new Vector3(-7.7f,0,266.2f);
        if(scenario=="south") car.GPS_DestinationPosition=new Vector3(26.5f,0,23.5f);
        if(scenario=="west") car.GPS_DestinationPosition=new Vector3(-58.3f,0,122.9f);
        if(scenario=="east") car.GPS_DestinationPosition=new Vector3(80.2f,0,86.8f);
        if(scenario!="straight") return;
        // Isolated, marked two-lane test strip above the scene. No saved scene edits.
        Strip("Asphalt",34.90f,0,0.2f,8,0.25f,true);
        foreach(float z in new[]{-3.6f,0,3.6f})
            Strip("Paint",35.006f,z,0.01f,0.15f,0.98f,false);
        foreach(float z in new[]{-4.1f,4.1f})
            Strip("Road edge",35.2f,z,0.4f,0.2f,0.52f,true);
        Physics.SyncTransforms();
        var origin=new Vector3(0,35.08f,-1.8f);
        var body=car.GetComponent<Rigidbody>();
        car.transform.SetPositionAndRotation(origin,Quaternion.Euler(0,90,0)); Physics.SyncTransforms();
        body.position=origin;
        body.rotation=Quaternion.Euler(0,90,0);
        body.velocity=body.angularVelocity=Vector3.zero;
        GPSNode prev=null;
        for(int i=0;i<=32;i++){
            var node=new GameObject("TestRoadNode").AddComponent<GPSNode>();
            node.transform.position=origin+Vector3.right*(10*i);
            if(prev) prev.nextNodes.Add(node);
            prev=node;
        }
        car.GPS_DestinationPosition=prev.transform.position;
    }
    static TrafficScenario[] tests;
    static int trial;
    static float began,nextTrial;
    static bool resetting;
    static void TrafficTick(SelfDriveCController car,ManualCController drive,double now){
        if(child.HasExited){End(10);return;}
        if(resetting){
            if(Time.time<nextTrial)return;
            car.Calculate_GPS();began=Time.time;resetting=false;
            return;
        }
        if(now<sample)return;
        sample=now+0.05;
        float time=Time.time-began;
        var p=car.Pilot;var t=car.transform;var pos=t.position;
        float v=car.GetComponent<Rigidbody>().velocity.magnitude*3.6f;
        string bay=p.Selected?p.Selected.name:"-";
        log.WriteLine(System.FormattableString.Invariant($"{tests[trial]},{time:F2},{pos.x:F2},{pos.z:F2},{t.eulerAngles.y:F1},{v:F2},{drive.maxKMH:F2},{drive.AppliedKmh:F2},{drive.ColFL.steerAngle:F2},{drive.ColFL.brakeTorque:F1},{p.Gap:F2},{p.Wanted:F2},{p.Mode},{bay},{car.Demo.LeadSpeed:F2},{car.Demo.Triggered},{drive.Stale},{car.Contacts}"));
        if(v>0.4f || pos.x<1)stopSince=now;
        bool done=pos.x>1 && now-stopSince>1.4;
        if(tests[trial]==TrafficScenario.StopGo)done=pos.x>65;
        if(tests[trial]==TrafficScenario.Adjacent && pos.x>72)done=true;
        if(tests[trial]==TrafficScenario.Follow && pos.x>105)done=true;
        if(tests[trial]==TrafficScenario.CutIn && pos.x>104)done=true;
        if(!done && time<35 && car.Contacts==0)return;
        Debug.Log($"CASE {tests[trial]} {pos} speed={v} mode={p.Mode} bay={bay} hits={car.Contacts}");
        if(++trial>=tests.Length){End(0);return;}
        car.StartDemo(tests[trial]);resetting=true;nextTrial=Time.time+0.7f;
    }
    static float[][] route;
    static double sample,stopSince;
    static StreamWriter log;
    static Vector2 Point(int i)=>new Vector2(route[i][0],route[i][1]);
    static int replies,last;
    static float maxTarget,maxSpeed;
    static V2RouteTest(){
        if(Application.isBatchMode && SessionState.GetBool(Flag,false)){
            start=EditorApplication.timeSinceStartup;
            EditorApplication.update+=Tick;
        }
    }
    public static void Run(){
        if(!Application.isBatchMode) return;
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        if(System.Environment.GetEnvironmentVariable("V2_TEST_DIR")!=null){
            var car=Object.FindObjectOfType<SelfDriveCController>();
            car.scenario=TrafficScenario.Off;
            car.autoPark=false;
            car.cityEnabled=true;
            car.cityCarCount=6;
            car.GPS_DestinationPosition=new Vector3(70.7f,0,195.5f);
        }
        SessionState.SetBool(Flag,true);
        EditorApplication.EnterPlaymode();
    }
    static void End(int result){
        EditorApplication.update-=Tick;
        SessionState.EraseBool(Flag);
        if(child!=null && !child.HasExited) child.Kill();
        Debug.Log($"V2_RESULT={result} replies={replies} maxTarget={maxTarget} maxSpeed={maxSpeed}");
        log?.Close(); EditorApplication.Exit(result);
    }
    static void Tick(){
        double now=EditorApplication.timeSinceStartup;
        if(now-start>420){End(7);return;}
        if(!EditorApplication.isPlaying || Time.frameCount<8) return;
        try {
            var car=Object.FindObjectOfType<SelfDriveCController>();
            if(!car){End(8);return;}
            var drive=car.GetComponent<ManualCController>();
            if(!prepared){ prepared=true; Prepare(car); return; }
            if(launched && tests!=null){TrafficTick(car,drive,now);return;}
            if(!launched){
                launched=true;
                route=SelfDriveCController.CalculateRouteArray(car.transform,car.GPS_DestinationPosition);
                if(route==null || route.Length<2){End(13);return;}
                var folder=Path.GetFullPath(TestFolder);
                Directory.CreateDirectory(folder);
                log=new StreamWriter(Path.Combine(folder,tests!=null?"traffic.csv":"drive.csv"));
                log.AutoFlush=true;
                began=Time.time;
                if(tests!=null) log.WriteLine("case,time,x,z,yaw,speed,cpp,applied,steer,brake,gap,wanted,mode,bay,lead,trigger,stale,hits");
                else log.WriteLine("time,x,z,yaw,speed,target,steer,motor,brake,stale,segment,error,remaining,ack,mode,gap,lead,returns,applied,bay,occupied,hits");
                using(var w=new StreamWriter(Path.Combine(folder,"route.csv")))
                    foreach(var p in route) w.WriteLine(System.FormattableString.Invariant($"{p[0]},{p[1]},{p[2]},{p[3]}"));
                car.Calculate_GPS();
                var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../CPP/build/Release/yolop_arge.exe"));
                var info=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                info.EnvironmentVariables["PATH"]=System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile)+@"\Downloads\opencv\build\x64\vc16\bin;"+info.EnvironmentVariables["PATH"];
                info.EnvironmentVariables["V2_SPEED_CAP"]=ceiling.ToString();
                Debug.Log($"SCENARIO {scenario} {ceiling} route={route.Length}");
                child=Process.Start(info);
                return;
            }
            if(child.HasExited){End(10);return;}
            using(var map=MemoryMappedFile.OpenExisting("SelfDriveControlRAM_V2"))
            using(var view=map.CreateViewAccessor()){
                int ack=view.ReadInt32(28);
                if(ack!=last && ack>0){last=ack; replies++;}
                maxTarget=Mathf.Max(maxTarget,view.ReadSingle(4));
            }
            maxSpeed=Mathf.Max(maxSpeed,car.GetComponent<Rigidbody>().velocity.magnitude);
            if(now<sample)return;
            sample=now+0.1;
            var t=car.transform;
            Vector2 pos=new Vector2(t.position.x,t.position.z);
            int idx=0;float best=999;
            for(int i=0;i<route.Length-1;i++){
                var d=Point(i+1)-Point(i);
                var e=pos-Point(i);
                float err=(e-d*Mathf.Clamp01(Vector2.Dot(e,d)/Mathf.Max(0.001f,d.sqrMagnitude))).magnitude;
                if(err<best){best=err;idx=i;}
            }
            float dist=Vector2.Distance(pos,Point(route.Length-1));
            float kmh=car.GetComponent<Rigidbody>().velocity.magnitude*3.6f;
            log.WriteLine(System.FormattableString.Invariant($"{Time.time:F2},{pos.x:F2},{pos.y:F2},{t.eulerAngles.y:F1},{kmh:F2},{drive.maxKMH:F2},{drive.ColFL.steerAngle:F2},{drive.ColFL.motorTorque:F1},{drive.ColFL.brakeTorque:F1},{(drive.Stale?1:0)},{idx},{best:F2},{dist:F2},{last},{car.Pilot.Mode},{car.Pilot.Gap:F2},{car.Pilot.Lead:F2},{car.Pilot.Returns},{drive.AppliedKmh:F2},{(car.Pilot.Selected?car.Pilot.Selected.name:"-")},{car.Pilot.OccupiedBays},{car.Contacts}"));
            if(kmh>0.5f || replies<5)stopSince=now;
            if(car.Contacts>0){End(14);return;}
            if(car.autoPark && car.Pilot.Parked && now-stopSince>1.2){End(0);return;}
            if(idx==route.Length-2 && dist<2 && now-stopSince>1.2 && drive.maxKMH==0 && !drive.Stale)End(car.autoPark?15:0);
            else if(now-stopSince>10 || best>15)End(12);
        } catch(System.Exception ex){Debug.LogException(ex); End(11);}
    }
}

