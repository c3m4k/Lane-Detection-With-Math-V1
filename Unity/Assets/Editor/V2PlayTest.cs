using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using Debug=UnityEngine.Debug;

// Explicit batch-mode entry point only. Never starts a process during normal editing.
[InitializeOnLoad]
public static class V2PlayTest {
    const string Flag="V2.Test";
    static Process child;
    static double start, disconnected;
    static bool launched;
    static int replies,last;
    static float maxTarget,maxSpeed;
    static V2PlayTest(){
        if(Application.isBatchMode && SessionState.GetBool(Flag,false)){
            start=EditorApplication.timeSinceStartup;
            EditorApplication.update+=Tick;
        }
    }
    public static void Run(){
        if(!Application.isBatchMode) return;
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(Flag,true);
        EditorApplication.EnterPlaymode();
    }
    static void End(int result){
        EditorApplication.update-=Tick;
        SessionState.EraseBool(Flag);
        if(child!=null && !child.HasExited) child.Kill();
        Debug.Log($"V2_RESULT={result} replies={replies} maxTarget={maxTarget} maxSpeed={maxSpeed}");
        EditorApplication.Exit(result);
    }
    static void Tick(){
        double now=EditorApplication.timeSinceStartup;
        if(now-start>65){End(7);return;}
        if(!EditorApplication.isPlaying || Time.frameCount<8) return;
        try {
            var car=Object.FindObjectOfType<SelfDriveCController>();
            if(!car){End(8);return;}
            var drive=car.GetComponent<ManualCController>();
            if(!launched){
                launched=true;
                car.Calculate_GPS();
                var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../CPP/build/Release/yolop_arge.exe"));
                var info=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                info.EnvironmentVariables["PATH"]=System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile)+@"\Downloads\opencv\build\x64\vc16\bin;"+info.EnvironmentVariables["PATH"];
                child=Process.Start(info);
                return;
            }
            if(disconnected>0){
                if(now-disconnected>1) End(drive.Stale && drive.ColFL.brakeTorque>0 && drive.ColFL.motorTorque==0 ? 0:9);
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
            if(replies>=30 && maxSpeed>0.5f && maxTarget>0){
                child.Kill();
                disconnected=now;
            }
        } catch(System.Exception ex){Debug.LogException(ex); End(11);}
    }
}
