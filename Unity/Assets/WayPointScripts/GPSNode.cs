using UnityEngine;
using System.Collections.Generic;

public class GPSNode : MonoBehaviour
{
    public List<GPSNode> nextNodes = new List<GPSNode>();

    // Unity Editöründe noktaları ve rotaları çizmek için
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.blue;
        Gizmos.DrawSphere(transform.position, 0.5f); // Noktanın boyutu

        if (nextNodes != null)
        {
            Gizmos.color = Color.green;
            foreach (GPSNode node in nextNodes)
            {
                if (node != null)
                {
                    Gizmos.DrawLine(transform.position, node.transform.position);
                }
            }
        }
    }
}