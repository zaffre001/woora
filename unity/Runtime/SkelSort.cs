using UnityEngine;
using UnityEngine.Rendering;

namespace Woora
{
    /// <summary>For figures that stand in a 3D scene: put it on the camera, and whoever has the feet further back on the ground is drawn first.
    /// By itself Unity goes by the distance to the camera, so a figure at the side can come out behind one that stands further back.
    /// It counts for everything see-through that this camera draws, not only for figures.</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class SkelSort : MonoBehaviour
    {
        [Tooltip("The direction away from the ground. For a 2D game seen from above, whose ground is the XY plane: 0, 0, -1.")] public Vector3 up = Vector3.up;

        Camera view; TransparencySortMode mode; Vector3 axis; // mode, axis: what the camera had before

        void OnEnable() { view = GetComponent<Camera>(); mode = view.transparencySortMode; axis = view.transparencySortAxis; RenderPipelineManager.beginCameraRendering += Seen; SkelPlayer.Sorters(1); }
        void OnDisable() { RenderPipelineManager.beginCameraRendering -= Seen; SkelPlayer.Sorters(-1); if (view == null) return; view.transparencySortMode = mode; view.transparencySortAxis = axis; }
        void OnPreCull() => Aim();                                                // the built-in pipeline
        void Seen(ScriptableRenderContext c, Camera camera) { if (camera == view) Aim(); } // any other

        void Aim()
        {
            var away = Away(view.transform.forward, view.transform.up, up); if (away == Vector3.zero) return;
            view.transparencySortMode = TransparencySortMode.CustomAxis; view.transparencySortAxis = away;
        }

        /// <summary>The direction along the ground that leads away from the camera. Straight down there is none in forward, but the top of the picture shows it.</summary>
        internal static Vector3 Away(Vector3 forward, Vector3 top, Vector3 up)
        {
            return Vector3.ProjectOnPlane(Vector3.Dot(forward, up) > 0 ? forward - top : forward + top, up).normalized;
        }
    }
}
