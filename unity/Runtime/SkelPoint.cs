using System;
using UnityEngine;

namespace Woora
{
    /// <summary>Keeps this object on a point of a figure, such as a sword in a hand. Works on a child of the figure and on any other object.
    /// To hold something a little off the point, make it a child of this object.</summary>
    [ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(100)] // after SkelPlayer, which poses in LateUpdate
    public sealed class SkelPoint : MonoBehaviour
    {
        public SkelPlayer player;
        [Tooltip("A name under points in rig.json.")] public string point = "";
        [Tooltip("Turn along with the point. Off: only the place.")] public bool followRotation = true;

        Rig rig; string named; AttachPoint found;            // what found was looked up for

        void Reset() { player = GetComponentInParent<SkelPlayer>(); }
        void OnEnable() { if (player == null) player = GetComponentInParent<SkelPlayer>(); named = null; LateUpdate(); }
        void LateUpdate()
        {
            var s = player == null ? null : player.Running; if (s == null || string.IsNullOrEmpty(point)) return;
            if (s.Rig != rig || named != point)
            {
                rig = s.Rig; named = point; found = null;
                if (player.transform.IsChildOf(transform)) { Debug.LogError($"{name}: this object carries the figure, so it cannot follow a point of it", this); return; }
                try { found = s.Rig.FindPoint(point); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); } // once, not every frame
            }
            if (found == null) return;
            s.Point(found, out float x, out float y, out float angle); var at = player.transform.TransformPoint(player.FromCanvas(x, y));
            if (Application.isPlaying || transform.position != at) transform.position = at; // in the editor a write counts as a change of the scene
            if (!followRotation) return;
            if (transform.IsChildOf(player.transform))
            {
                // local, so that the figure's own mirroring and scaling come along
                var above = Quaternion.identity; for (var t = transform.parent; t != player.transform; t = t.parent) above = t.localRotation * above;
                var r = Quaternion.Inverse(above) * Quaternion.Euler(0, 0, -angle); if (Application.isPlaying || transform.localRotation != r) transform.localRotation = r;
            }
            else
            {
                float c = Mathf.Cos(angle * Mathf.Deg2Rad), d = Mathf.Sin(angle * Mathf.Deg2Rad); Vector3 right = player.transform.TransformVector(c, -d, 0).normalized, up = player.transform.TransformVector(d, c, 0).normalized, face = Vector3.Cross(right, up);
                if (face == Vector3.zero) return; // the figure is squashed flat
                var r = Quaternion.LookRotation(face, Vector3.Cross(face, right)); if (Application.isPlaying || transform.rotation != r) transform.rotation = r; // a mirrored figure shows the back, which looks the same as the mirror image
            }
        }
    }
}
