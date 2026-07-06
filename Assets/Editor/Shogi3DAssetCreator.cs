#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ShogiBeyond;
using UnityEditor;
using UnityEngine;

public static class Shogi3DAssetCreator
{
    private const string MaterialDir = "Assets/Materials/Board3D";
    private const string PrefabDir = "Assets/Prefabs/Board3D";
    private const string ResourcesBoardDir = "Assets/Resources/Board3D";
    private const string PieceBodyMeshPath = "Assets/Prefabs/Board3D/GeneratedShogiPieceBody.asset";

    private static readonly string[] JapaneseFontNames =
    {
        "Yu Gothic UI",
        "Yu Gothic",
        "Meiryo",
        "MS Gothic",
    };

    private static readonly (string Name, string Label)[] Pieces =
    {
        ("fu", "\u6b69\u5175"),
        ("kyosha", "\u9999\u8eca"),
        ("keima", "\u6842\u99ac"),
        ("ginsho", "\u9280\u5c06"),
        ("kinsho", "\u91d1\u5c06"),
        ("kakugyo", "\u89d2\u884c"),
        ("hisha", "\u98db\u8eca"),
        ("ousho", "\u738b"),
    };

    [MenuItem("SHOGI BEYOND/3D/Create Board And Piece Prefabs")]
    public static void CreateBoardAndPiecePrefabs()
    {
        AssetDatabase.Refresh();
        EnsureFolders();

        var pieceBodyMaterial = CreateOpaquePieceBodyMaterial();
        var senteMaterial = CreateNeonMaterial("Piece_Sente_Cyan", new Color(0.02f, 0.95f, 1f), new Color(0f, 0.85f, 1f), 4.2f);
        var goteMaterial = CreateNeonMaterial("Piece_Gote_Pink", new Color(1f, 0.1f, 0.45f), new Color(1f, 0.05f, 0.38f), 4.2f);
        pieceBodyMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry - 100;
        senteMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;
        goteMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;
        var boardMaterial = CreateNeonMaterial("Board_DarkNavy", new Color(0.01f, 0.025f, 0.08f), new Color(0f, 0.12f, 0.28f), 0.2f);
        var gridMaterial = CreateNeonMaterial("Board_Grid_Cyan", new Color(0f, 0.8f, 1f), new Color(0f, 0.95f, 1f), 2.4f);
        var highlightMaterial = CreateNeonMaterial("Board_Cell_Highlight", new Color(0.55f, 0.05f, 1f), new Color(0.75f, 0f, 1f), 1.6f);
        var labelFont = CreateJapaneseLabelFont();
        var pieceBodyMesh = CreatePieceBodyMeshAsset();

        DeleteOldGeneratedPiecePrefabs();
        foreach (var piece in Pieces)
            CreatePiecePrefab(piece.Name, piece.Label, pieceBodyMesh, pieceBodyMaterial, senteMaterial, goteMaterial, labelFont);

        CreateBoardPrefab(boardMaterial, gridMaterial, highlightMaterial);
        CreateStandardSetupPreviewPrefab();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog(
            "SHOGI BEYOND 3D",
            "Created shogi 3D piece prefabs, board prefab, and standard setup preview.\n\nOpen Assets/Prefabs/Board3D and drag Board3D_StandardSetupPreview.prefab into a scene.",
            "OK");
    }

    private static void EnsureFolders()
    {
        Directory.CreateDirectory(MaterialDir);
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(ResourcesBoardDir);
    }

    private static void DeleteOldGeneratedPiecePrefabs()
    {
        if (!Directory.Exists(PrefabDir))
            return;

        foreach (var path in Directory.GetFiles(PrefabDir, "Piece3D_*.prefab"))
            AssetDatabase.DeleteAsset(path.Replace("\\", "/"));
        foreach (var path in Directory.GetFiles(ResourcesBoardDir, "Piece3D_*.prefab"))
            AssetDatabase.DeleteAsset(path.Replace("\\", "/"));
    }

    private static Material CreateNeonMaterial(string name, Color baseColor, Color emissionColor, float emissionStrength)
    {
        var path = $"{MaterialDir}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }

        SetMaterialColor(material, "_BaseColor", baseColor);
        SetMaterialColor(material, "_Color", baseColor);
        SetMaterialColor(material, "_EmissionColor", emissionColor * emissionStrength);
        ForceOpaqueMaterial(material);
        if (emissionStrength > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            material.DisableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
        SetMaterialFloat(material, "_Smoothness", emissionStrength > 0f ? 0.62f : 0.28f);
        SetMaterialFloat(material, "_Metallic", emissionStrength > 0f ? 0.08f : 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material CreateOpaquePieceBodyMaterial()
    {
        var path = $"{MaterialDir}/Piece_Body_Black.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Unlit/Color")
            ?? Shader.Find("Standard");

        if (material == null)
        {
            material = new Material(shader) { name = "Piece_Body_Black" };
            AssetDatabase.CreateAsset(material, path);
        }
        else if (shader != null && material.shader != shader)
        {
            material.shader = shader;
        }

        var black = new Color(0f, 0f, 0f, 1f);
        SetMaterialColor(material, "_BaseColor", black);
        SetMaterialColor(material, "_Color", black);
        SetMaterialColor(material, "_EmissionColor", Color.black);
        ForceOpaqueMaterial(material);
        material.DisableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry - 100;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void ForceOpaqueMaterial(Material material)
    {
        SetMaterialFloat(material, "_Surface", 0f);
        SetMaterialFloat(material, "_Blend", 0f);
        SetMaterialFloat(material, "_AlphaClip", 0f);
        SetMaterialFloat(material, "_ZWrite", 1f);
        SetMaterialFloat(material, "_ZWriteControl", 1f);
        SetMaterialFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        SetMaterialFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        SetMaterialFloat(material, "_Cull", (float)UnityEngine.Rendering.CullMode.Off);
        SetMaterialFloat(material, "_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        material.SetOverrideTag("RenderType", "Opaque");
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHATEST_ON");
    }

    private static void SetMaterialColor(Material material, string property, Color color)
    {
        if (material.HasProperty(property))
            material.SetColor(property, color);
    }

    private static void SetMaterialFloat(Material material, string property, float value)
    {
        if (material.HasProperty(property))
            material.SetFloat(property, value);
    }

    private static void CreatePiecePrefab(string name, string label, Mesh bodyMesh, Material bodyMaterial, Material senteMaterial, Material goteMaterial, Font labelFont)
    {
        var root = new GameObject($"Piece3D_{name}");
        CreatePieceBody(root.transform, bodyMesh, bodyMaterial);

        var labelCharacters = CreatePieceLabels(root.transform, label, labelFont);
        CreatePieceNeonFrame(root.transform, senteMaterial);
        var collider = root.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, 0.115f, 0.02f);
        collider.size = new Vector3(0.74f, 0.25f, 0.98f);

        var controller = root.AddComponent<ShogiPiece3D>();
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (var renderer in renderers)
        {
            if (renderer.gameObject.name == "Label" || renderer.gameObject.name.Contains("LabelChar"))
                continue;

            if (renderer.gameObject.name.Contains("TopInlay") || renderer.gameObject.name.Contains("LabelPlate"))
            {
                renderer.enabled = false;
                continue;
            }

            renderer.sharedMaterial = renderer.gameObject.name.Contains("EdgeGlow") || renderer.gameObject.name.Contains("PieceFrame") ? senteMaterial : bodyMaterial;
        }

        Assign(controller, "renderers", renderers);
        Assign(controller, "label", labelCharacters.Length > 0 ? labelCharacters[0] : null);
        Assign(controller, "labelCharacters", labelCharacters);
        Assign(controller, "bodyMaterial", bodyMaterial);
        Assign(controller, "senteMaterial", senteMaterial);
        Assign(controller, "goteMaterial", goteMaterial);

        var prefabPath = $"{PrefabDir}/Piece3D_{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, $"{ResourcesBoardDir}/Piece3D_{name}.prefab");
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void CreatePieceBody(Transform parent, Mesh mesh, Material material)
    {
        var go = new GameObject("PieceBody");
        go.transform.SetParent(parent, false);

        var meshFilter = go.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        renderer.receiveShadows = true;
    }

    private static Mesh CreatePieceBodyMeshAsset()
    {
        var mesh = CreatePieceBodyMesh();
        AssetDatabase.DeleteAsset(PieceBodyMeshPath);
        AssetDatabase.CreateAsset(mesh, PieceBodyMeshPath);
        AssetDatabase.ImportAsset(PieceBodyMeshPath);
        return AssetDatabase.LoadAssetAtPath<Mesh>(PieceBodyMeshPath);
    }

    private static Mesh CreatePieceBodyMesh()
    {
        var bottom = new[]
        {
            new Vector3(-0.34f, 0.000f, -0.44f),
            new Vector3(0.34f, 0.000f, -0.44f),
            new Vector3(0.275f, 0.000f, 0.18f),
            new Vector3(0f, 0.000f, 0.49f),
            new Vector3(-0.275f, 0.000f, 0.18f),
        };
        var top = new[]
        {
            new Vector3(-0.34f, 0.255f, -0.44f),
            new Vector3(0.34f, 0.255f, -0.44f),
            new Vector3(0.275f, 0.205f, 0.18f),
            new Vector3(0f, 0.155f, 0.49f),
            new Vector3(-0.275f, 0.205f, 0.18f),
        };

        var vertices = bottom.Concat(top).ToArray();
        var triangles = new[]
        {
            5, 7, 6, 5, 8, 7, 5, 9, 8,
            0, 2, 1, 0, 3, 2, 0, 4, 3,
            0, 1, 6, 0, 6, 5,
            1, 2, 7, 1, 7, 6,
            2, 3, 8, 2, 8, 7,
            3, 4, 9, 3, 9, 8,
            4, 0, 5, 4, 5, 9,
        };

        var mesh = new Mesh { name = "GeneratedShogiPieceBody" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Component[] CreatePieceLabels(Transform parent, string label, Font labelFont)
    {
        var labelRoot = new GameObject("Label");
        labelRoot.transform.SetParent(parent, false);
        labelRoot.transform.localPosition = Vector3.zero;
        labelRoot.transform.localRotation = Quaternion.identity;

        var characters = label.ToCharArray();
        var result = new Component[Mathf.Max(1, characters.Length)];
        var spacing = characters.Length <= 1 ? 0f : 0.215f;
        var startZ = spacing * (characters.Length - 1) * 0.5f;

        for (var i = 0; i < result.Length; i++)
        {
            var go = new GameObject($"LabelChar_{i}");
            go.transform.SetParent(labelRoot.transform, false);
            var z = startZ - spacing * i;
            go.transform.localPosition = new Vector3(0f, TopYAtZ(z) + 0.018f, z);
            go.transform.localRotation = Quaternion.Euler(94.5f, 0f, 0f);
            go.transform.localScale = Vector3.one;

            var textMesh = go.AddComponent<TextMesh>();
            if (labelFont != null)
                textMesh.font = labelFont;

            textMesh.text = i < characters.Length ? characters[i].ToString() : "";
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.fontSize = 128;
            textMesh.characterSize = 0.018f;
            textMesh.color = new Color(0.08f, 0.95f, 1f, 1f);

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && labelFont != null)
                renderer.sharedMaterial = labelFont.material;

            result[i] = textMesh;
        }

        return result;
    }

    private static void CreatePieceNeonFrame(Transform parent, Material defaultMaterial)
    {
        var root = new GameObject("PieceFrame");
        root.transform.SetParent(parent, false);

        var top = new[]
        {
            new Vector3(-0.34f, 0.268f, -0.44f),
            new Vector3(0.34f, 0.268f, -0.44f),
            new Vector3(0.275f, 0.218f, 0.18f),
            new Vector3(0f, 0.168f, 0.49f),
            new Vector3(-0.275f, 0.218f, 0.18f),
        };
        var lower = new[]
        {
            new Vector3(-0.34f, 0.014f, -0.44f),
            new Vector3(0.34f, 0.014f, -0.44f),
            new Vector3(0.275f, 0.014f, 0.18f),
            new Vector3(0f, 0.014f, 0.49f),
            new Vector3(-0.275f, 0.014f, 0.18f),
        };

        for (var i = 0; i < top.Length; i++)
            CreateFrameLine(root.transform, $"PieceFrame_Top_{i}", defaultMaterial, top[i], top[(i + 1) % top.Length]);

        for (var i = 0; i < lower.Length; i++)
            CreateFrameLine(root.transform, $"PieceFrame_Bottom_{i}", defaultMaterial, lower[i], lower[(i + 1) % lower.Length]);

        for (var i = 0; i < top.Length; i++)
            CreateFrameLine(root.transform, $"PieceFrame_Side_{i}", defaultMaterial, lower[i], top[i]);

        // Keep the frame to real outer edges only. Diagonal rails through the volume look
        // like hidden back-side bones leaking through the opaque piece body.
    }

    private static float TopYAtZ(float z)
    {
        if (z <= 0.18f)
            return Mathf.Lerp(0.255f, 0.205f, Mathf.InverseLerp(-0.44f, 0.18f, z));

        return Mathf.Lerp(0.205f, 0.155f, Mathf.InverseLerp(0.18f, 0.49f, z));
    }

    private static void CreateFrameLine(Transform parent, string name, Material material, params Vector3[] points)
    {
        CreateFrameSegment(parent, name + "_Glow", material, 0.024f, points);
        CreateFrameSegment(parent, name, material, 0.008f, points);
    }

    private static void CreateFrameSegment(Transform parent, string name, Material material, float width, params Vector3[] points)
    {
        for (var i = 0; i < points.Length - 1; i++)
            CreateFrameCuboid(parent, $"{name}_{i}", material, width, points[i], points[i + 1]);
    }

    private static void CreateFrameCuboid(Transform parent, string name, Material material, float width, Vector3 from, Vector3 to)
    {
        var delta = to - from;
        var length = delta.magnitude;
        if (length <= 0.0001f)
            return;

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = (from + to) * 0.5f;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, delta.normalized);
        go.transform.localScale = new Vector3(width, width, length);
        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    private static Font CreateJapaneseLabelFont()
    {
        var font = Font.CreateDynamicFontFromOSFont(JapaneseFontNames, 128);
        if (font == null)
            Debug.LogWarning("Japanese OS font was not found. Piece labels may not render Japanese glyphs.");
        return font;
    }

    private static void CreateBoardPrefab(Material boardMaterial, Material gridMaterial, Material highlightMaterial)
    {
        var root = new GameObject("Board3D");
        var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
        surface.name = "Board_Surface";
        surface.transform.SetParent(root.transform, false);
        surface.transform.localPosition = new Vector3(0f, -0.035f, 0f);
        surface.transform.localScale = new Vector3(9.4f, 0.06f, 9.4f);
        surface.GetComponent<Renderer>().sharedMaterial = boardMaterial;
        SetMaterialFloat(boardMaterial, "_Smoothness", 0.82f);
        SetMaterialFloat(boardMaterial, "_Metallic", 0.18f);
        UnityEngine.Object.DestroyImmediate(surface.GetComponent<BoxCollider>());

        const float boardSize = 9f;
        const float half = boardSize * 0.5f;
        for (var i = 0; i <= 9; i++)
        {
            var offset = -half + i;
            var zT = Mathf.InverseLerp(-half, half, offset);
            var horizontalMaterial = CreateBoardGridMaterial(i, zT);
            CreateGridLine(root.transform, $"Grid_Z_{i}", new Vector3(0f, 0.006f, offset), new Vector3(boardSize, 0.025f, 0.025f), horizontalMaterial);

            for (var segment = 0; segment < 9; segment++)
            {
                var centerZ = -half + segment + 0.5f;
                var t = Mathf.InverseLerp(-half, half, centerZ);
                var segmentMaterial = CreateBoardGridMaterial(segment, t);
                CreateGridLine(
                    root.transform,
                    $"Grid_X_{i}_{segment}",
                    new Vector3(offset, 0.005f, centerZ),
                    new Vector3(0.025f, 0.025f, 1f),
                    segmentMaterial);
            }
        }

        var cells = new GameObject("Cells");
        cells.transform.SetParent(root.transform, false);
        for (var y = 0; y < 9; y++)
        {
            for (var x = 0; x < 9; x++)
            {
                var cell = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cell.name = $"Cell_{x}_{y}";
                cell.transform.SetParent(cells.transform, false);
                cell.transform.localPosition = new Vector3(x - 4f, 0.025f, 4f - y);
                cell.transform.localScale = new Vector3(0.94f, 0.02f, 0.94f);
                cell.GetComponent<Renderer>().sharedMaterial = highlightMaterial;
                cell.GetComponent<Renderer>().enabled = false;
                var collider = cell.GetComponent<BoxCollider>();
                collider.isTrigger = true;
            }
        }

        var prefabPath = $"{PrefabDir}/Board3D.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, $"{ResourcesBoardDir}/Board3D.prefab");
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void CreateStandardSetupPreviewPrefab()
    {
        var root = new GameObject("Board3D_StandardSetupPreview");
        var preview = root.AddComponent<ShogiBoard3DPreview>();

        Assign(preview, "boardPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Board3D.prefab"));
        Assign(preview, "fuPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_fu.prefab"));
        Assign(preview, "kyoshaPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_kyosha.prefab"));
        Assign(preview, "keimaPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_keima.prefab"));
        Assign(preview, "ginshoPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_ginsho.prefab"));
        Assign(preview, "kinshoPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_kinsho.prefab"));
        Assign(preview, "kakugyoPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_kakugyo.prefab"));
        Assign(preview, "hishaPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_hisha.prefab"));
        Assign(preview, "oushoPrefab", AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Piece3D_ousho.prefab"));
        preview.BuildStandardSetupPreview();

        var prefabPath = $"{PrefabDir}/Board3D_StandardSetupPreview.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void CreateGridLine(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name = name;
        line.transform.SetParent(parent, false);
        line.transform.localPosition = position;
        line.transform.localScale = scale;
        line.GetComponent<Renderer>().sharedMaterial = material;
        UnityEngine.Object.DestroyImmediate(line.GetComponent<BoxCollider>());
    }

    private static Material CreateBoardGridMaterial(int index, float t)
    {
        var cyan = new Color(0f, 0.95f, 1f);
        var pink = new Color(1f, 0.08f, 0.52f);
        var color = Color.Lerp(cyan, pink, Mathf.Clamp01(t));
        return CreateNeonMaterial($"Board_Grid_Gradient_{index:00}_{Mathf.RoundToInt(t * 100f):000}", color, color, 2.7f);
    }

    private static void Assign(UnityEngine.Object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(target, value);
        EditorUtility.SetDirty(target);
    }

}
#endif
