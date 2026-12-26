using System.Collections.Generic;
using UnityEngine;

// Transform at bay centre; forward points along the road. Positive offset is right.
public class V2ParkingBay : MonoBehaviour
{
    public static readonly List<V2ParkingBay> All=new List<V2ParkingBay>();
    public CityZone zone;
    public float lateralOffset=3.6f;
    void OnEnable(){if(!All.Contains(this)) All.Add(this);}
    void OnDisable(){All.Remove(this);}
    public const float Approach=15f;
    public bool clearStreetPoles=true;
    static readonly System.Text.RegularExpressions.Regex PoleName=new System.Text.RegularExpressions.Regex(
        @"^pole(?:[ _.-]*\d+)*(?:\s*\((?:\d+|clone)\))*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public Vector3 EntryLocal(float z){
        float q=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-Approach,-4,z));
        return new Vector3((q-1)*lateralOffset,0,z);
    }
    bool BlocksEntry(Vector3 world){
        var p=transform.InverseTransformPoint(world);
        if(Mathf.Abs(p.y)>1.5f || p.z < -Approach || p.z>4.5f)return false;
        if(p.z>=-4.5f && Mathf.Abs(p.x)<=2.1f)return true;
        return Mathf.Abs(p.x-EntryLocal(p.z).x)<=1.35f;
    }
    // Pole_1 is also a child mesh of Pole1. Always disable the whole lamp.
    public static bool IsLampRoot(Transform pole){
        return pole && pole.gameObject.activeInHierarchy && PoleName.IsMatch(pole.name) &&
            (!pole.parent || !PoleName.IsMatch(pole.parent.name));
    }
    public bool ClearPole(Transform pole){
        if(!Application.isPlaying || !clearStreetPoles || !isActiveAndEnabled ||
           !IsLampRoot(pole) || pole.gameObject.scene!=gameObject.scene ||
           transform.IsChildOf(pole) || !BlocksEntry(pole.position))return false;
        pole.gameObject.SetActive(false);
        Debug.Log($"[Parking] {name} cleared {pole.name} at {pole.position}",this);
        return true;
    }
    // Start runs after AddComponent callers finish assigning the bay offset.
    void Start(){
        if(!clearStreetPoles)return;
        foreach(var pole in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            ClearPole(pole);
    }
    void OnDrawGizmos(){
        var old=Gizmos.matrix;
        Gizmos.matrix=transform.localToWorldMatrix;
        Gizmos.color=Color.cyan;
        Gizmos.DrawWireCube(Vector3.up*0.1f,new Vector3(2.6f,0.2f,6));
        Gizmos.matrix=old;
    }
}
