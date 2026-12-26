using UnityEngine;

// Identification for traffic colliders without wheel physics.
public class V2Vehicle : MonoBehaviour
{
    Vector3 last;
    public Vector3 Velocity {get;private set;}
    void OnEnable(){last=transform.position;}
    void FixedUpdate(){
        var body=GetComponent<Rigidbody>();
        Velocity=body && !body.isKinematic ? body.velocity : (transform.position-last)/Time.fixedDeltaTime;
        last=transform.position;
    }
}
