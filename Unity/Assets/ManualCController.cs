using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ManualCController : MonoBehaviour
{
    public GameObject FL;
    public GameObject FR;
    public GameObject RL;
    public GameObject RR;

    public WheelCollider ColFL;
    public WheelCollider ColFR;
    public WheelCollider ColRL;
    public WheelCollider ColRR;

    public float maxAngle = 40f;
    public float maxPower = 500f;

    [System.NonSerialized] public TrafficPilot pilot;
    public float AppliedKmh {get;private set;}
    public float maxKMH = 0f;

    private Rigidbody rb;

    double stamp=double.NegativeInfinity;
    float integral, effort;
    public bool Stale => Time.realtimeSinceStartupAsDouble-stamp>=0.25;
    public void Accept(float kmh,double captured) { maxKMH=kmh; stamp=captured; }
    public void StopNow(){ stamp=double.NegativeInfinity; maxKMH=0; }
#if UNITY_EDITOR
    void OnCollisionEnter(Collision hit) {
        if(Application.isBatchMode) Debug.Log($"BODY {hit.collider.name} {hit.GetContact(0).point} {hit.GetContact(0).normal}");
    }
#endif
    void Awake(){ rb=GetComponent<Rigidbody>(); StopNow(); }

    void FixedUpdate()
    {
        float speed=rb.velocity.magnitude;
        float command=pilot!=null && pilot.Active ? pilot.Command : maxKMH;
        AppliedKmh=Stale?0:command;
        float error=command/3.6f-speed;
        if(Stale || command<=0) {
            integral=0; effort=-0.65f;
        } else {
            float dt=Time.fixedDeltaTime;
            // Proportional term in effort per m/s. Integrate only outside saturation.
            if(Mathf.Abs(error)<(command>=59.5f?0.005f:0.05f)) error=0;
            float p=0.205f*error;
            float age=(float)(Time.realtimeSinceStartupAsDouble-stamp);
            if(age<=0.10f && (Mathf.Abs(p+integral)<0.30f || error*integral<0))
                integral=Mathf.Clamp(integral+error*dt*0.065f,-0.07f,0.085f);
            float request=Mathf.Clamp(p+integral,-0.55f,0.30f);
            effort=Mathf.MoveTowards(effort,request,dt*3.2f);
            // Near cruise, taper to slightly below the measured road-load torque.
            // Keep braking independent of this upper bound on positive effort.
            float speedKmh=speed*3.6f;
            if(speedKmh>39.4f && command>speedKmh-0.6f && command<speedKmh+0.6f){
                float load=0.026f*(command/60f);
                integral=Mathf.Min(integral,load+0.006f);
                effort=Mathf.Min(effort,Mathf.Max(0,load+(command-speedKmh)*0.16f));
            }
            if(speedKmh>=60f) effort=Mathf.Min(0,effort);
            if(age>0.10f) effort=Mathf.Min(0,effort);
        }
        if(pilot!=null && pilot.Active && pilot.Brake>0){
            integral=Mathf.Min(0,integral);
            effort=Mathf.Min(effort,-pilot.Brake);
        }
        ColFL.motorTorque=ColFR.motorTorque=ColRL.motorTorque=ColRR.motorTorque=Mathf.Max(0,effort)*maxPower;
        ColFL.brakeTorque=ColFR.brakeTorque=ColRL.brakeTorque=ColRR.brakeTorque=Mathf.Max(0,-effort)*maxPower;
    }

    void VirtualWheels()
    {
        Vector3 pos;
        Quaternion rot;

        ColFL.GetWorldPose(out pos, out rot);
        FL.transform.position = pos;
        FL.transform.rotation = rot;

        ColFR.GetWorldPose(out pos, out rot);
        FR.transform.position = pos;
        FR.transform.rotation = rot;

        ColRL.GetWorldPose(out pos, out rot);
        RL.transform.position = pos;
        RL.transform.rotation = rot;

        ColRR.GetWorldPose(out pos, out rot);
        RR.transform.position = pos;
        RR.transform.rotation = rot;
    }
}
