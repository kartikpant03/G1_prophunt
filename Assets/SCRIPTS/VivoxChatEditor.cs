using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(VivoxChat))]
public class VivoxChatEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("Toggle Echo Test (hear yourself)"))
                ((VivoxChat)target).ToggleEchoTest();
        }
    }
}