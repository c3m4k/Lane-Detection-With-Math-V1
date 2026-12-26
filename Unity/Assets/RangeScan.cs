using UnityEngine;

// Idealised horizontal spinning range sensor. Only first-return distances leave
// the ray model. No vehicle IDs, transforms, classifications or velocities.
public sealed class RangeScan {
    const int N=720;
    const float MaxRange=72;
    readonly float[] ranges=new float[N];
    readonly Vector3[] dirs=new Vector3[N];
    readonly Vector3[] points=new Vector3[N];
    int count;
    Vector3 origin;
    Quaternion yaw;
    float scanTime=-100;
    public int Count=>count;
    public RangeScan(){
        for(int i=0;i<N;i++) dirs[i]=Quaternion.Euler(0,i*360f/N,0)*Vector3.forward;
    }
    public bool Capture(Transform sensor){
        if(Time.fixedTime-scanTime<0.049f)return false;
        scanTime=Time.fixedTime;
        origin=sensor.position+Vector3.up*0.74f;
        yaw=Quaternion.Euler(0,sensor.eulerAngles.y,0);
        count=0;
        for(int i=0;i<N;i++){
            var dir=yaw*dirs[i];
            if(Physics.Raycast(origin,dir,out var hit,MaxRange,~0,QueryTriggerInteraction.Ignore)){
                ranges[i]=Mathf.Round(hit.distance*100f)*0.01f;
                points[count++]=origin+dir*ranges[i];
            }else ranges[i]=MaxRange;
        }
        return true;
    }
    public bool Seen(Vector3 p){
        var local=Quaternion.Inverse(yaw)*(p-origin);local.y=0;
        float angle=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
        int i=(N+Mathf.RoundToInt(angle*N/360))%N;
        return local.magnitude+0.12f<ranges[i];
    }
    public float First(Vector3 center,Quaternion rotation,float width,float halfLength){
        var f=rotation*Vector3.forward;
        var r=rotation*Vector3.right;
        float first=100;
        for(int i=0;i<count;i++){
            var delta=points[i]-center;
            if(Mathf.Abs(Vector3.Dot(delta,r))>width)continue;
            float z=Vector3.Dot(delta,f);
            if(Mathf.Abs(z)<=halfLength && z<first)first=z;
        }
        return first;
    }
}
