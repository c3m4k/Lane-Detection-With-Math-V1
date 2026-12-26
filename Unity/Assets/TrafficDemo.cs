using UnityEngine;
public enum TrafficScenario {Off,Stationary,StopGo,Follow,HardBrake,CutIn,Adjacent,ParkFree,ParkSecond,ParkFull,ParkBlocked}

public sealed class TrafficDemo
{
    readonly GameObject root=new GameObject("V2 traffic scenario");
    readonly SelfDriveCController car;
    readonly TrafficScenario scene;
    Rigidbody actor;
    float velocity,elapsed;
    bool triggered,blocked;
    const float Y=35, Lane=-1.8f;
    public bool Triggered=>triggered;
    public float LeadSpeed=>velocity;
    public void Close(){root.SetActive(false);Object.Destroy(root);}
    void Box(string name,float x,float y,float z,float length,float height,float width,float shade,bool solid){
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);
        o.name=name; o.transform.SetParent(root.transform);
        o.transform.position=new Vector3(x,Y+y,z);
        o.transform.localScale=new Vector3(length,height,width);
        o.GetComponent<Collider>().enabled=solid;
        o.GetComponent<Renderer>().material.color=new Color(shade,shade,shade);
    }
    Rigidbody Vehicle(float x,float z){
        var o=Object.Instantiate(car.trafficModel,new Vector3(x,Y+0.015f,z),Quaternion.Euler(0,90,0),root.transform);
        o.name="Traffic vehicle";
        var shape=o.AddComponent<BoxCollider>();
        shape.size=new Vector3(1.55f,1.32f,3.35f);
        shape.center=Vector3.up*0.68f;
        var b=o.AddComponent<Rigidbody>();
        b.isKinematic=true;
        o.AddComponent<V2Vehicle>();
        return b;
    }
    public TrafficDemo(SelfDriveCController ego,TrafficScenario choice){
        car=ego;scene=choice;
        bool parking=choice>=TrafficScenario.ParkFree;
        Box("Asphalt",120,-0.1f,0,280,0.2f,8,0.25f,true);
        foreach(float z in new[]{0,3.6f})Box("Paint",120,0.006f,z,280,0.01f,0.15f,0.98f,false);
        if(parking){
            Box("Right line",11,0.006f,-3.6f,62,0.01f,0.15f,0.98f,false);
            Box("Right line",184,0.006f,-3.6f,152,0.01f,0.15f,0.98f,false);
            Box("Parking apron",75,-0.1f,-5.5f,66,0.2f,3,0.28f,true);
            for(int i=0;i<3;i++){
                float x=60+20*i,z=Lane-3.6f;
                var o=new GameObject("P"+(i+1));
                o.transform.SetParent(root.transform);
                o.transform.SetPositionAndRotation(new Vector3(x,Y,z),Quaternion.Euler(0,90,0));
                o.AddComponent<V2ParkingBay>();
                foreach(float end in new[]{x-3,x+3})Box("Bay end",end,0.008f,z,0.12f,0.01f,2.6f,1,false);
                Box("Bay side",x,0.008f,z-1.3f,6,0.01f,0.12f,1,false);
                if(choice==TrafficScenario.ParkFull || (choice==TrafficScenario.ParkSecond && i==0)) Vehicle(x,z);
            }
        }else{
            Box("Right line",120,0.006f,-3.6f,280,0.01f,0.15f,0.98f,false);
            switch(choice){
                case TrafficScenario.StopGo: actor=Vehicle(52,Lane);break;
                case TrafficScenario.Stationary: actor=Vehicle(85,Lane);break;
                case TrafficScenario.Follow: actor=Vehicle(30,Lane); velocity=6;break;
                case TrafficScenario.HardBrake: actor=Vehicle(26,Lane);velocity=9;break;
                case TrafficScenario.CutIn: actor=Vehicle(58,1.8f);velocity=3;break;
                case TrafficScenario.Adjacent: actor=Vehicle(42,1.8f);break;
            }
        }
        Vector3 origin=new Vector3(0,Y+0.08f,Lane);
        var rb=ego.GetComponent<Rigidbody>();
        ego.transform.SetPositionAndRotation(origin,Quaternion.Euler(0,90,0));
        rb.position=origin;rb.rotation=ego.transform.rotation;
        rb.velocity=rb.angularVelocity=Vector3.zero;
        GPSNode prev=null;
        for(int i=0;i<=(parking?14:20);i++){
            var node=new GameObject("Traffic GPS").AddComponent<GPSNode>();
            node.transform.SetParent(root.transform);
            node.transform.position=origin+Vector3.right*(10*i);
            if(prev) prev.nextNodes.Add(node);
            prev=node;
        }
        ego.GPS_DestinationPosition=prev.transform.position;
        Physics.SyncTransforms();
    }
    public void Step(){
        float x=car.transform.position.x;
        if(scene==TrafficScenario.ParkBlocked && !blocked && x>47){
            blocked=true; Vehicle(60,Lane-3.6f);
        }
        if(!actor || x<0.15f)return;
        float dt=Time.fixedDeltaTime;
        Vector3 pos=actor.position;
        if(scene==TrafficScenario.StopGo && (triggered || car.Pilot.Mode=="Stopped")){
            triggered=true;elapsed+=dt;
            if(elapsed>2) velocity=Mathf.Min(5,velocity+1.6f*dt);
        }
        if(scene==TrafficScenario.HardBrake && (triggered || (x>58 && pos.x-x<24))){
            triggered=true; velocity=Mathf.Max(0,velocity-8*dt);
        }
        if(scene==TrafficScenario.CutIn && pos.x-x<31) triggered=true;
        if(triggered && scene==TrafficScenario.CutIn){
            elapsed+=dt;pos.z=Mathf.SmoothStep(1.8f,Lane,elapsed/1.65f);
        }
        pos.x+=velocity*dt;
        actor.MovePosition(pos);
    }
}
