using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildAudioProbe
{
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Offline probe").AddComponent<AudioProbe>();
        const string path="Assets/AudioProbe.unity";
        if(!EditorSceneManager.SaveScene(scene,path)) throw new Exception("Cannot save probe scene");
        PlayerSettings.companyName="ReCamTests";
        PlayerSettings.productName="OfflineAudioCheck";
        PlayerSettings.runInBackground=true;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        var report=BuildPipeline.BuildPlayer(new[] {path},Path.GetFullPath("Player/AudioCheck.exe"),
            BuildTarget.StandaloneWindows64,BuildOptions.None);
        if(report.summary.result!=BuildResult.Succeeded) throw new Exception("Audio probe build failed");
    }
}
