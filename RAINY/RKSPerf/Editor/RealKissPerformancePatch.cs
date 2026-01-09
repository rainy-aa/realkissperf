using UnityEngine;
using UnityEditor;
using System.IO;
using System.Text.RegularExpressions;

public class RealKissPerformancePatch : EditorWindow
{
    private const string PATCH_TAG = "// rainy perf patch";
    private const string SHADER_PATH = "Assets/SuperNekoya/RealKiss/Resources/Materials/Shaders/OpenLitRKS/OpenLitRKS.shader";

    [MenuItem("Tools/RAINY/RealKiss Perf Patch")]
    public static void ShowWindow()
    {
        GetWindow<RealKissPerformancePatch>("RealKiss Perf Patch");
    }

    private string status = "";
    private bool alreadyPatched = false;
    private bool shaderFound = false;

    private void OnEnable()
    {
        CheckShader();
    }

    private void CheckShader()
    {
        string fullPath = Path.GetFullPath(SHADER_PATH);

        if (File.Exists(fullPath))
        {
            shaderFound = true;
            string content = File.ReadAllText(fullPath);
            alreadyPatched = content.Contains(PATCH_TAG);

            if (alreadyPatched)
                status = "Shader already patched.";
            else
                status = "Ready to patch.";
        }
        else
        {
            shaderFound = false;
            alreadyPatched = false;
            status = "RealKiss Addon not detected.";
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Expected path:");
        EditorGUILayout.LabelField(SHADER_PATH, EditorStyles.wordWrappedLabel);
        GUILayout.Space(5);

        if (shaderFound)
        {
            EditorGUILayout.HelpBox("RealKiss Addon detected.", MessageType.Info);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "RealKiss Addon not detected.\n\n" +
                "Please ensure RealKiss is imported at the expected location:\n" +
                SHADER_PATH,
                MessageType.Warning);
        }

        GUILayout.Space(10);
        EditorGUILayout.LabelField("Status:");
        EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
        GUILayout.Space(10);

        EditorGUI.BeginDisabledGroup(!shaderFound || alreadyPatched);
        if (GUILayout.Button("Apply Patch"))
        {
            ApplyPatch();
        }
        EditorGUI.EndDisabledGroup();

        EditorGUI.BeginDisabledGroup(!shaderFound || !alreadyPatched);
        if (GUILayout.Button("Revert Patch"))
        {
            RevertPatch();
        }
        EditorGUI.EndDisabledGroup();

        GUILayout.Space(10);
        if (GUILayout.Button("Refresh"))
        {
            CheckShader();
        }

        GUILayout.Space(20);
        EditorGUILayout.HelpBox(
            "Reduces unnecessary shader variants to improve first-render performance:\n" +
            "- multi_compile_fwdbase -> minimal shadow variants\n" +
            "- multi_compile_fwdadd -> POINT/SPOT only\n" +
            "- multi_compile_fog -> shader_feature (opt-in)\n" +
            "- Adds skip_variants for unused features",
            MessageType.Info);
    }

    private void ApplyPatch()
    {
        if (!shaderFound) return;

        string fullPath = Path.GetFullPath(SHADER_PATH);
        string backupPath = fullPath + ".backup";
        string content = File.ReadAllText(fullPath);
        string original = content;

        // validate expected patterns exist before patching
        string patternSkipVariants = @"#pragma skip_variants[^\r\n]+";
        string patternFwdBase = @"#pragma multi_compile_fwdbase\s*\r?\n\s*#pragma multi_compile_fog";
        string patternFwdAdd = @"#pragma multi_compile_fwdadd\s*\r?\n\s*#pragma multi_compile_fog";

        bool hasSkipVariants = Regex.IsMatch(content, patternSkipVariants);
        bool hasFwdBase = Regex.IsMatch(content, patternFwdBase);
        bool hasFwdAdd = Regex.IsMatch(content, patternFwdAdd);

        if (!hasSkipVariants || !hasFwdBase || !hasFwdAdd)
        {
            string missing = "";
            if (!hasSkipVariants) missing += "- skip_variants directive\n";
            if (!hasFwdBase) missing += "- multi_compile_fwdbase + fog pattern\n";
            if (!hasFwdAdd) missing += "- multi_compile_fwdadd + fog pattern\n";

            status = "Patch failed: shader structure not recognized.";
            Debug.LogError("[RealKiss Perf Patch] Shader structure changed. Missing patterns:\n" + missing);
            EditorUtility.DisplayDialog(
                "Patch Failed",
                "The shader structure has changed and is not compatible with this patch.\n\n" +
                "Missing expected patterns:\n" + missing + "\n" +
                "Please check for an updated version of this patcher.",
                "OK");
            return;
        }

        // create backup
        File.WriteAllText(backupPath, content);

        // patch 1: add skip_variants after existing skip_variants line
        content = Regex.Replace(
            content,
            patternSkipVariants,
            "$0\n        #pragma skip_variants DIRECTIONAL_COOKIE POINT_COOKIE SPOT_COOKIE SHADOWS_CUBE SHADOWS_DEPTH VERTEXLIGHT_ON" + PATCH_TAG,
            RegexOptions.None
        );

        // patch 2: replace multi_compile_fwdbase + multi_compile_fog in ForwardBase
        content = Regex.Replace(
            content,
            patternFwdBase,
            "#pragma multi_compile_fragment _ SHADOWS_SCREEN " + PATCH_TAG +
            "\n            #pragma shader_feature_local_fragment _ FOG_LINEAR FOG_EXP FOG_EXP2 " + PATCH_TAG
        );

        // patch 3: replace multi_compile_fwdadd + multi_compile_fog in ForwardAdd
        content = Regex.Replace(
            content,
            patternFwdAdd,
            "#pragma multi_compile_fragment POINT SPOT " + PATCH_TAG +
            "\n            #pragma shader_feature_local_fragment _ FOG_LINEAR FOG_EXP FOG_EXP2 " + PATCH_TAG
        );

        content = Regex.Replace(content, @"\r\n|\r|\n", "\r\n");

        File.WriteAllText(fullPath, content);
        AssetDatabase.Refresh();

        alreadyPatched = true;
        status = "Patch applied successfully. Backup saved to .backup file.";
        Debug.Log("[RealKiss Perf Patch] Patch applied. Backup: " + backupPath);
    }

    private void RevertPatch()
    {
        if (!shaderFound) return;

        string fullPath = Path.GetFullPath(SHADER_PATH);
        string backupPath = fullPath + ".backup";

        if (File.Exists(backupPath))
        {
            File.WriteAllText(fullPath, File.ReadAllText(backupPath));
            File.Delete(backupPath);
            AssetDatabase.Refresh();

            alreadyPatched = false;
            status = "Patch reverted from backup.";
            Debug.Log("[RealKiss Perf Patch] Reverted to backup.");
        }
        else
        {
            status = "No backup file found. Cannot revert.";
            Debug.LogWarning("[RealKiss Perf Patch] No backup file found.");
        }
    }
}
