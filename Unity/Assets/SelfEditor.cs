#if UNITY_EDITOR
using UnityEngine;
using UnityEditor; // Required for custom inspector tools

[CustomEditor(typeof(SelfDriveCController))] // Links this editor script to your component
public class SelfEditor : Editor 
{
    public override void OnInspectorGUI() 
    {
        // 1. Draw the default inspector fields (variables, sliders, etc.)
        DrawDefaultInspector(); 

        // Get a reference to the actual script instance
        SelfDriveCController myScript = (SelfDriveCController)target;

        // 2. Add space and create the custom button
        GUILayout.Space(15);
        if (GUILayout.Button("Calculate GPS", GUILayout.Height(30))) 
        {
            // Call the function when clicked
            myScript.Calculate_GPS(); 
        }
    }
}

#endif
