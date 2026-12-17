using System;
using System.Collections.Generic;
using UnityEngine;

namespace Woora
{
    /// <summary>Gives the PolygonCollider2D on this object the outline of an area of a figure, wherever the object itself is.</summary>
    [ExecuteAlways, DefaultExecutionOrder(100), RequireComponent(typeof(PolygonCollider2D))] // after SkelPlayer, which poses in LateUpdate
    public sealed class SkelArea : MonoBehaviour
    {
        public SkelPlayer player;
        [Tooltip("A name under areas in rig.json.")] public string area = "";

        Rig rig; string named; Area found;                   // what found was looked up for
        PolygonCollider2D body; readonly List<Vector2> path = new List<Vector2>(); // path: as last written

        void Reset() { player = GetComponentInParent<SkelPlayer>(); }
        void OnEnable() { if (player == null) player = GetComponentInParent<SkelPlayer>(); body = GetComponent<PolygonCollider2D>(); named = null; LateUpdate(); }
        void LateUpdate()
        {
            var s = player == null ? null : player.Running; if (s == null || body == null || string.IsNullOrEmpty(area)) return;
            if (s.Rig != rig || named != area)
            {
                rig = s.Rig; named = area; found = null; path.Clear();
                try { found = s.Rig.FindArea(area); } catch (ArgumentException e) { Debug.LogError($"{name}: {e.Message}", this); } // once, not every frame
            }
            if (found == null) return;
            var from = s.Area(found); var m = transform == player.transform ? Matrix4x4.identity : transform.worldToLocalMatrix * player.transform.localToWorldMatrix; var off = body.offset;
            // a new path makes Unity build the collider again, so one that has moved less than a hundredth of a pixel stays
            float least = m.MultiplyVector(new Vector3(0.01f / player.pixelsPerUnit, 0)).sqrMagnitude; bool moved = path.Count != found.Count; if (moved) { path.Clear(); for (int i = 0; i < found.Count; i++) path.Add(default); }
            for (int i = 0; i < found.Count; i++) { Vector2 p = m.MultiplyPoint3x4(player.FromCanvas(from[2 * i], from[2 * i + 1])); p -= off; moved |= (p - path[i]).sqrMagnitude > least; }
            if (!moved) return;
            for (int i = 0; i < found.Count; i++) path[i] = (Vector2)m.MultiplyPoint3x4(player.FromCanvas(from[2 * i], from[2 * i + 1])) - off;
            if (body.pathCount != 1) body.pathCount = 1; body.SetPath(0, path);
        }
    }
}
