#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ShogiPiecePreviewCreator
{
    private const string ModelPath = "Assets/Models/ShogiPiece/shogi_piece_base.fbx";
    private const string PreviewScenePath = "Assets/Scenes/ShogiPiecePreview.unity";

    [MenuItem("SHOGI BEYOND/3D/Create Shogi Piece Preview Scene")]
    public static void CreatePreviewScene()
    {
        AssetDatabase.Refresh();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null)
        {
            EditorUtility.DisplayDialog(
                "Shogi Piece Preview",
                "Model not found or not imported:\n" + ModelPath + "\n\nOpen the Project window, right-click Assets, and choose Refresh. If it still fails, re-run the Blender script.",
                "OK");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        instance.name = "ShogiPiece_Base_Preview";
        instance.transform.position = Vector3.zero;
        instance.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        instance.transform.localScale = Vector3.one * 2.6f;

        var labelObject = new GameObject("Preview_Label_King");
        labelObject.transform.position = new Vector3(0f, 0.09f, 0.12f);
        labelObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var text = labelObject.AddComponent<TextMesh>();
        text.text = "K";
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 96;
        text.characterSize = 0.018f;
        text.color = new Color(0.1f, 0.95f, 1f, 1f);

        var cameraObject = new GameObject("Preview Camera");
        var camera = cameraObject.AddComponent<Camera>();
        cameraObject.transform.position = new Vector3(0f, -3.0f, 2.2f);
        cameraObject.transform.rotation = Quaternion.Euler(58f, 0f, 0f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.01f, 0.02f, 0.08f, 1f);
        camera.fieldOfView = 38f;
        camera.nearClipPlane = 0.01f;

        var lightObject = new GameObject("Preview Key Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Rectangle;
        light.intensity = 650f;
        light.range = 5f;
        lightObject.transform.position = new Vector3(0f, -1.8f, 2.4f);
        lightObject.transform.rotation = Quaternion.Euler(55f, 0f, 0f);

        var rimObject = new GameObject("Preview Cyan Rim Light");
        var rim = rimObject.AddComponent<Light>();
        rim.type = LightType.Point;
        rim.color = new Color(0f, 0.85f, 1f);
        rim.intensity = 80f;
        rim.range = 3f;
        rimObject.transform.position = new Vector3(-1.2f, 0.4f, 1.0f);

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, PreviewScenePath);
        Selection.activeObject = instance;
        EditorGUIUtility.PingObject(instance);

        EditorUtility.DisplayDialog(
            "Shogi Piece Preview",
            "Preview scene created:\n" + PreviewScenePath + "\n\nIf the Scene view is empty, double-click ShogiPiece_Base_Preview in the Hierarchy and press F.",
            "OK");
    }
}
#endif
