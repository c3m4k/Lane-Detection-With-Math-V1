using UnityEngine;
using System.Collections.Generic;
public enum CityZone {Any,Market,North,East}

// World construction and scripted traffic only. No list of actors or bay
// states is shared with TrafficPilot or RangeScan.
public sealed class CityNetwork {
    readonly SelfDriveCController car;
    readonly Transform root=new GameObject("City | Roads and traffic").transform;
    readonly List<Driver> cars=new List<Driver>();
    readonly List<Vector3> line=new List<Vector3>();
    readonly List<float> station=new List<float>();
    readonly Dictionary<Color,Material> materials=new Dictionary<Color,Material>();
    bool running;
    class Driver {
        public Rigidbody rb;
        public float s,v,cruise;
        public Transform[] wheels;
    }
    static readonly Color asphalt=new Color(.24f,.25f,.26f), concrete=new Color(.67f,.65f,.6f);
    public CityNetwork(SelfDriveCController owner){
        car=owner;
        Block(-31.3f,87.97f,CityZone.Market);
        Block(-31.3f,116.7f,CityZone.North);
        Block(60.6f,116.7f,CityZone.East);
        // Rounded outer circuit on the right-hand lanes of the city grid.
        Arc(-50.85f,94.3f,180);Arc(80.2f,94.3f,90);
        Arc(80.2f,110.4f,0);Arc(-50.85f,110.4f,-90);
        Append(line[0]);
        for(int i=0;i<owner.cityCarCount;i++){
            float s=(11+i*Length/owner.cityCarCount)%Length;
            var rb=Vehicle(At(s),Quaternion.LookRotation(At(s+0.4f)-At(s)),i);
            cars.Add(new Driver{rb=rb,s=s,cruise=4.6f+0.45f*(i%4),wheels=new[]{
                rb.transform.Find("Wheel_FL"),rb.transform.Find("Wheel_FR"),rb.transform.Find("Wheel_BL"),rb.transform.Find("Wheel_BR")}});
        }
        Physics.SyncTransforms();
    }
    public void StartTraffic(){running=true;}
    void Append(Vector3 p){
        station.Add(line.Count==0?0:Length+Vector3.Distance(line[line.Count-1],p));
        line.Add(p);
    }
    float Length=>station[station.Count-1];
    void Arc(float x,float z,float start){
        for(int i=0;i<=18;i++){
            float angle=(start+90-i*5)*Mathf.Deg2Rad;
            Append(new Vector3(x+7.4f*Mathf.Sin(angle),0.06f,z+7.4f*Mathf.Cos(angle)));
        }
    }
    Vector3 At(float s){
        s=Mathf.Repeat(s,Length);
        int i=station.BinarySearch(s);
        if(i>=0)return line[i];
        i=~i;
        return Vector3.Lerp(line[i-1],line[i],Mathf.InverseLerp(station[i-1],station[i],s));
    }
    Rigidbody Vehicle(Vector3 pos,Quaternion rot,int id){
        var obj=Object.Instantiate(car.trafficModel,pos,rot,root);
        obj.name="City car "+id;
        var box=obj.AddComponent<BoxCollider>();box.size=new Vector3(1.55f,1.32f,3.35f);box.center=Vector3.up*0.68f;
        var rb=obj.AddComponent<Rigidbody>();rb.isKinematic=true;
        var mesh=obj.transform.Find("Body");
        if(mesh){
            Color[] colors={new Color(.65f,.22f,.16f),new Color(.12f,.33f,.52f),new Color(.8f,.78f,.67f),new Color(.3f,.44f,.39f)};
            mesh.GetComponent<Renderer>().material.color=colors[id%4];
        }
        return rb;
    }
    void Box(string name,Vector3 center,Vector3 size,Color color,bool solid=false){
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;
        o.transform.SetParent(root);o.transform.position=center;o.transform.localScale=size;
        o.GetComponent<Collider>().enabled=solid;
        var renderer=o.GetComponent<Renderer>();
        if(!materials.TryGetValue(color,out var mat)){
            mat=renderer.material;mat.color=color;materials.Add(color,mat);
        }
        renderer.sharedMaterial=mat;
    }
    void Block(float x,float z,CityZone zone){
        // Replace only the straight tiles between the crossings, including their kerbs.
        float lo=999,hi=-999;
        var tiles=new HashSet<GameObject>();
        for(float u=x-18;u<=x+18;u+=1){
            if(!Physics.Raycast(new Vector3(u,3,z-1.1f),Vector3.down,out var ray,4,~0,QueryTriggerInteraction.Ignore))continue;
            var mesh=ray.collider;
            if(!mesh.name.StartsWith("Road")) continue;
            if(!tiles.Add(mesh.gameObject))continue;
            var b=mesh.bounds;
            Debug.Log($"PAVING {zone} {mesh.name} {b}");
            lo=Mathf.Min(lo,b.min.x);hi=Mathf.Max(hi,b.max.x);
        }
        if(hi-lo<35 || hi-lo>44){Debug.LogError("City block geometry missing "+zone+" "+lo+" "+hi);return;}
        foreach(var tile in tiles){
            // RoadParts1 is also an ancestor of the city. Only replace its own mesh.
            tile.GetComponent<MeshCollider>().enabled=false;
            tile.GetComponent<MeshRenderer>().enabled=false;
        }
        float len=hi-lo; x=(lo+hi)*0.5f;
        Debug.Log($"CITY_BLOCK {zone} {lo} {hi} {z}");
        Box("Road "+zone,new Vector3(x,-.04f,z-1.55f),new Vector3(len,.2f,7.7f),asphalt,true);
        Box("Walkway",new Vector3(x,.14f,z+3.99f),new Vector3(len,.28f,3.52f),concrete,true);
        Box("Walkway",new Vector3(x,.14f,z-6.15f),new Vector3(len,.28f,2),concrete,true);
        for(float i=lo+1;i<hi-1;i+=3.5f)
            Box("Divider",new Vector3(i,.066f,z),new Vector3(1.7f,.009f,.1f),Color.white);
        Box("Edge",new Vector3(x,.066f,z+2.12f),new Vector3(len,.008f,.08f),Color.white);
        for(int i=0;i<5;i++){
            float sx=lo+4+8*i;
            if(car.streetTree){
                var tree=Object.Instantiate(car.streetTree,new Vector3(sx,.01f,z-8.4f),Quaternion.Euler(0,30*i,0),root);
                tree.transform.localScale=Vector3.one*2.15f;
            }
            if(car.streetBench && i%2==0){
                var seat=Object.Instantiate(car.streetBench,new Vector3(sx,.28f,z-6.6f),Quaternion.identity,root);
                seat.transform.localScale=Vector3.one*2f;
            }
        }
        for(int i=0;i<2;i++){
            var target=new Vector3(i==0?lo+16.5f:hi-5.6f,.06f,z-4.0f);
            var o=new GameObject(zone+" P"+(i+1));o.transform.SetParent(root);
            o.transform.SetPositionAndRotation(target,Quaternion.Euler(0,90,0));
            var bay=o.AddComponent<V2ParkingBay>();bay.zone=zone;bay.lateralOffset=2.91f;
            for(int side=-1;side<=1;side+=2)
                Box("Stall",target+new Vector3(side*3,.009f,.23f),new Vector3(.1f,.01f,2.19f),Color.white);
            Box("Stall",target+new Vector3(0,.009f,1.32f),new Vector3(6,.01f,.1f),Color.white);
            Box("Parking sign post",target+new Vector3(3,1,-1.78f),new Vector3(.06f,2,.06f),Color.gray,true);
            Box("P",target+new Vector3(3,2,-1.78f),new Vector3(.07f,.77f,.64f),new Color(.03f,.23f,.68f));
            var sign=new GameObject("Parking label").AddComponent<TextMesh>();
            sign.transform.SetParent(root);sign.transform.position=target+new Vector3(2.95f,2,-1.78f);
            sign.transform.rotation=Quaternion.Euler(0,90,0);
            sign.anchor=TextAnchor.MiddleCenter;sign.fontSize=64;sign.characterSize=.085f;sign.text="P";
            if((i==0 && zone!=CityZone.North) || (i==1 && zone==CityZone.North)) Vehicle(target,o.transform.rotation,10+(int)zone);
        }
        // The old kerb now lies on asphalt. Static batched meshes can remain
        // visible at their original location when only the transform is moved.
        int cleared=0;
        foreach(var pole in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)){
            if(!V2ParkingBay.IsLampRoot(pole) || pole.gameObject.scene!=root.gameObject.scene)continue;
            var p=pole.position;
            if(p.x<lo-.35f || p.x>hi+.35f || Mathf.Abs(p.y-.06f)>1.5f ||
               p.z<z-5.35f || p.z>z-1.65f)continue;
            pole.gameObject.SetActive(false);
            cleared++;
        }
        Debug.Log($"[Parking] {zone} cleared {cleared} lamps from former kerb");
    }
    public void Step(){
        if(!running)return;
        float dt=Time.fixedDeltaTime;
        foreach(var d in cars){
            var pos=At(d.s);
            var tangent=(At(d.s+0.5f)-pos).normalized;
            float target=Vector3.Angle(tangent,At(d.s+6)-pos)>4?3.1f:d.cruise;
            foreach(var other in cars){
                if(other==d)continue;
                float gap=Mathf.Repeat(other.s-d.s,Length);
                target=Mathf.Min(target,Mathf.Max(0,(gap-6)*0.75f));
            }
            // NPC right of way logic only. Never used by the ego controller.
            var ego=car.transform.position;
            var delta=ego-pos;
            // Cross traffic yields before entering the ego vehicle's projected lane.
            // Do not hold a vehicle that is already leaving the conflict.
            if(delta.sqrMagnitude<625){
                var forward=car.transform.forward;
                float look=Mathf.Clamp(car.GetComponent<Rigidbody>().velocity.magnitude*2.4f,4,13);
                for(float k=1;k<19;k+=0.5f){
                    var ahead=At(d.s+k);
                    var diff=ahead-ego;
                    var lateral=diff-forward*Mathf.Clamp(Vector3.Dot(diff,forward),0,look);
                    if(lateral.magnitude<1.96f && Vector3.Dot(ego-pos,tangent)>0){
                        float room=Mathf.Max(0,k-4.2f);
                        target=Mathf.Min(target,Mathf.Sqrt(5*room));
                        if(room<0.3f && delta.magnitude<4.6f)d.v=0;
                        break;
                    }
                }
            }
            d.v=Mathf.MoveTowards(d.v,target,dt*(d.v>target?5.5f:1.45f));
            d.s=Mathf.Repeat(d.s+d.v*dt,Length);
            d.rb.MovePosition(At(d.s));d.rb.MoveRotation(Quaternion.LookRotation(At(d.s+.4f)-At(d.s-.4f)));
            foreach(var w in d.wheels)if(w)w.Rotate(d.rb.transform.right,d.v*dt/.258f*Mathf.Rad2Deg,Space.World);
        }
    }
}
