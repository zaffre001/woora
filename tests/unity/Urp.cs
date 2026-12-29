// Copied by tests/unity/test.sh into a Unity project that has the Universal Render Pipeline, as Assets/Check/Urp.cs. Not part of the package.
// Makes the project use URP with the two renderers that people use, the usual one and the 2D one, and lets Look draw each figure with both.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WooraCheck
{
    public static class Urp
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Look.Ways = new[] { new Look.Way { Name = "URP", Set = c => c.GetUniversalAdditionalCameraData().SetRenderer(0) }, new Look.Way { Name = "URP 2D", Set = c => c.GetUniversalAdditionalCameraData().SetRenderer(1) } };
        }

#if UNITY_EDITOR
        const string At = "Assets/Check/URP.asset";
        /// <summary>For -executeMethod, before the check itself: writes the settings of URP and quits. URP finishes them when the editor starts again.</summary>
        public static void Setup()
        {
            var usual = ScriptableObject.CreateInstance<UniversalRendererData>(); UnityEditor.AssetDatabase.CreateAsset(usual, "Assets/Check/Renderer.asset");
            var flat = ScriptableObject.CreateInstance<Renderer2DData>(); UnityEditor.AssetDatabase.CreateAsset(flat, "Assets/Check/Renderer2D.asset");
            var a = UniversalRenderPipelineAsset.Create(usual); UnityEditor.AssetDatabase.CreateAsset(a, At);
            var o = new UnityEditor.SerializedObject(a); var list = o.FindProperty("m_RendererDataList"); list.arraySize = 2; list.GetArrayElementAtIndex(1).objectReferenceValue = flat; o.ApplyModifiedPropertiesWithoutUndo();
            GraphicsSettings.defaultRenderPipeline = a; for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = null; } // no level has a pipeline of its own
            UnityEditor.AssetDatabase.SaveAssets(); UnityEditor.EditorApplication.Exit(0);
        }
#endif
    }
}
