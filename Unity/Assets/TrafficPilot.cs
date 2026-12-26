using UnityEngine;

// All range checks use colliders in the local physics scene. No commands are sent
// back to the planner: the actuator layer retains the last word on braking.
public sealed class TrafficPilot
{
    readonly SelfDriveCController ego;
    readonly Transform t;
    readonly Rigidbody body;
    readonly RangeScan laser=new RangeScan();
    float previous=100,lastTime=-1;
    public float Lead {get;private set;}
    public int Returns=>laser.Count;
    public int ObservedBays {get;private set;}
    public int OccupiedBays {get;private set;}
    V2ParkingBay bay;
    bool entering,parked,abort;
    float stopped;
    Vector3[] road;
    int segment;
    bool[] junction;
    public void SetRoute(float[][] route){
        if(route==null || route.Length<2){road=null;return;}
        junction=new bool[route.Length];
        for(int i=0;i<route.Length;i++)junction[i]=route[i][3]>0;
        road=new Vector3[route.Length];segment=0;
        for(int i=0;i<road.Length;i++) road[i]=new Vector3(route[i][0],0,route[i][1]);
    }
    // Project onto the current GPS segment. A small steering correction must not
    // be extrapolated as a turn for the entire sensor range.
    float Progress(){
        var p=t.position;p.y=0;
        while(segment<road.Length-2 && Vector3.Dot(p-road[segment+1],road[segment+1]-road[segment])>=0) segment++;
        return Mathf.Max(0,Vector3.Dot(p-road[segment],(road[segment+1]-road[segment]).normalized));
    }
    Vector3 Ahead(float distance,out Quaternion facing){
        for(int i=segment;i<road.Length-1;i++){
            var d=road[i+1]-road[i];float len=d.magnitude;
            if(len<0.01f) continue;
            if(distance<=len || i==road.Length-2){
                facing=Quaternion.LookRotation(d);
                return road[i]+d.normalized*distance+Vector3.up*t.position.y;
            }
            distance-=len;
        }
        facing=t.rotation;return t.position+t.forward*distance;
    }
    public bool Active {get;private set;}
    public float Gap {get;private set;}
    public float Wanted {get;private set;}
    public float Steering {get;private set;}
    public float Command {get;private set;}
    public float Brake {get;private set;}
    public string Mode {get;private set;}
    public string ParkingStatus {get;private set;}
    public bool Parked=>parked;
    public V2ParkingBay Selected=>bay;
    public TrafficPilot(SelfDriveCController car,Rigidbody rb){ego=car;t=car.transform;body=rb;Reset();}
    public void Reset(){
        previous=100;Lead=0;lastTime=-1;
        road=null;
        bay=null; entering=parked=abort=Active=false;
        stopped=Brake=Command=0; Mode="Standby"; ParkingStatus="";
    }
    bool Obstructed(Vector3 ground,Quaternion rot,Vector3 half){
        return laser.First(ground,rot,half.x,half.z)<90;
    }
    bool Free(V2ParkingBay b){
        if(Obstructed(b.transform.position,b.transform.rotation,new Vector3(1.23f,0.50f,3))){
            OccupiedBays++;return false;
        }
        // Negative evidence is insufficient. Require a clear line of sight
        // through the bay instead of treating an occluded space as empty.
        int visible=0;
        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            if(laser.Seen(b.transform.TransformPoint(x*0.85f,0,z*2)))visible++;
        if(visible>=8)ObservedBays++;
        return visible>=8;
    }
    const float Approach=V2ParkingBay.Approach;
    Vector3 PathPoint(V2ParkingBay b,float z)=>b.transform.TransformPoint(b.EntryLocal(z));
    bool ClearEntry(V2ParkingBay b,float z){
        for(float k=Mathf.Max(z,-Approach);k<0;k+=1){
            var point=PathPoint(b,k);
            var rot=Quaternion.LookRotation(PathPoint(b,k+0.3f)-point);
            if(Obstructed(point,rot,new Vector3(0.94f,0.46f,1.75f)))return false;
        }
        return Free(b);
    }
    void Parking(float speed){
        if(parked || abort){Hold(parked?"Parked":"Parking blocked");return;}
        if(!ego.autoPark && !entering)return;
        if(entering && !bay){abort=true;Hold("Bay removed");return;}
        if(!entering){
            bay=null;
            float nearest=42;
            foreach(var b in V2ParkingBay.All){
                if(!b || (ego.Demo==null && ego.parkingZone!=CityZone.Any && b.zone!=ego.parkingZone) || Vector3.Dot(t.forward,b.transform.forward)<0.87f)continue;
                var local=b.transform.InverseTransformPoint(t.position);
                if(Mathf.Abs(local.y)>1 || Mathf.Abs(local.x+b.lateralOffset)>1.1f ||
                    -local.z>nearest || -local.z<Approach-1)continue;
                if(!Free(b)) continue;
                nearest=-local.z;bay=b;
            }
            ParkingStatus=bay?"Bay "+bay.name:"No free bay in range";
            if(!bay)return;
            Command=Mathf.Min(Command,3.6f*Mathf.Sqrt(2.6f*Mathf.Max(0,nearest-Approach-3)+4));
            if(nearest>Approach)return;
            if(speed>3.4f || Command<=0 || !ClearEntry(bay,-Approach)){
                ParkingStatus="Entry unavailable";
                bay=null;return;
            }
            entering=true;
        }
        var spot=bay.transform;
        var pos=spot.InverseTransformPoint(t.position);
        if(!ClearEntry(bay,pos.z)){
            abort=true; Hold("Parking blocked");return;
        }
        Mode="Parking";
        // Rear-axle Pure Pursuit. Extend the path along the bay to straighten.
        var localGoal=t.InverseTransformPoint(PathPoint(bay,pos.z+1.65f));
        float dz=localGoal.z+0.975f;
        Steering=Mathf.Clamp(Mathf.Atan2(4.068f*localGoal.x,dz*dz+localGoal.x*localGoal.x)*Mathf.Rad2Deg/ego.maxAngle,-1,1);
        Command=Mathf.Min(7.2f,Mathf.Sqrt(Mathf.Max(0,-pos.z)*1.85f)*3.6f);
        if(pos.z>=-0.39f){
            Hold("Aligning");
            stopped=speed<0.09f?stopped+Time.fixedDeltaTime:0;
            if(stopped>0.45f){
                parked=Mathf.Abs(pos.x)<0.38f && Mathf.Abs(pos.z)<0.65f && Vector3.Angle(t.forward,spot.forward)<7;
                abort=!parked;
            }
        }
    }
    void Hold(string mode){Mode=mode;Command=Steering=0;Brake=0.8f;}
    public void Step(float steer,ManualCController drive){
        float speed=body.velocity.magnitude;
        Steering=steer; Brake=0; Command=drive.maxKMH; Active=true;
        Mode="Cruise"; Gap=100; Wanted=3+1.65f*speed;
        if(drive.Stale || !ego.isActiveAndEnabled){Hold("No command");return;}
        bool fresh=laser.Capture(t);
        ObservedBays=OccupiedBays=0;
        Parking(speed);
        // During parking ClearEntry checks the full swept path and destination.
        // Extrapolating the current wheel angle past the bay would hit street furniture.
        if(parked || abort || entering)return;
        // Follow a short projected arc, then use the forward corridor on straights.
        float k=Mathf.Tan(drive.ColFL.steerAngle*Mathf.Deg2Rad)/2.034f;
        float horizon=Mathf.Clamp(speed*3.6f+12,15,75);
        if((road==null || entering) && Mathf.Abs(k)>0.01f) horizon=Mathf.Min(horizon,1.1f/Mathf.Abs(k)+3);
        float lead=0;
        bool useRoad=road!=null && !entering;
        float progress=useRoad?Progress():0;
        if(useRoad && junction[segment] && progress<1.5f){
            // Look beyond the stop line before committing to the crossing.
            var cross=road[segment]+Vector3.up*t.position.y+t.forward*5.9f;
            if(laser.First(cross,Quaternion.Euler(0,t.eulerAngles.y,0),4.0f,2.15f)<90){
                Hold("Yield");return;
            }
        }
        for(float s=0;s<horizon;s+=4){
            float m=s+2, angle=k*m;
            Vector3 offset=Mathf.Abs(k)<0.0001f?Vector3.forward*m:new Vector3((1-Mathf.Cos(angle))/k,0,Mathf.Sin(angle)/k);
            Quaternion rot=Quaternion.Euler(0,t.eulerAngles.y+angle*Mathf.Rad2Deg,0);
            Vector3 center=t.TransformPoint(offset)+Vector3.up*0.68f;
            if(useRoad && m>8) center=Ahead(progress+m,out rot)+Vector3.up*0.68f;
            float nearest=laser.First(center,rot,0.87f,2f);
            if(nearest<90){ Gap=Mathf.Max(0,m+nearest-1.65f);break; }
        }
        if(fresh){
            float dt=Time.fixedTime-lastTime;
            if(Gap>=80 || dt>0.22f || previous>=80 || Mathf.Abs(Gap-previous)>2.5f)Lead=0;
            else {
                float measured=Mathf.Clamp(speed+(Gap-previous)/Mathf.Max(dt,0.01f),-12,26);
                Lead=Mathf.Lerp(Lead,measured,0.42f);
            }
            previous=Gap;lastTime=Time.fixedTime;
        }
        if(Gap>=80)return;
        lead=Mathf.Abs(Lead)<0.4f?0:Lead;
        float closing=Mathf.Max(0,speed-lead);
        float desired=Mathf.Max(0,lead+0.52f*(Gap-Wanted));
        // A closing-speed profile for stopped traffic avoids a long crawl near standstill.
        if(Mathf.Abs(lead)<0.25f)
            desired=Mathf.Max(0,Mathf.Sqrt(2.9f*Mathf.Max(0,Gap-3.05f))-0.87f);
        float cap=3.6f*desired;
        if(cap<Command){Command=cap;Mode="Following";}
        float required=closing*closing/(2*Mathf.Max(0.1f,Gap-2.6f));
        if(Gap<2.6f || (closing>0.8f && (required>3.3f || Gap/closing<1.1f))){
            Command=0; Brake=1; Mode="AEB";
        } else if(Gap<3.65f && lead<0.3f){
            Command=0; Brake=0.75f; Mode="Stopped";
        } else if(required>1.0f && speed>desired){
            Brake=Mathf.Clamp(required/6.5f,0.15f,0.85f);
        }
    }
}
