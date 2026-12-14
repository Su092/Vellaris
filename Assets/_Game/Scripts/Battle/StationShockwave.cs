using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    internal sealed class StationShockwave : MonoBehaviour
    {
        const float Reach = 15f, PushDistance = 3f, WaveSpeed = 10f, BandWidth = .75f;
        const int Sectors = 72, Rows = 4;

        BattleSession game;
        Bounds terrainBounds;
        float height, radius;
        Mesh mesh;
        MeshRenderer waveRenderer;
        readonly Vector3[] directions = new Vector3[Sectors];
        readonly Vector3[] vertices = new Vector3[Sectors * Rows];
        readonly Color32[] colors = new Color32[Sectors * Rows];
        readonly HashSet<BattleEnemy> pushed = new HashSet<BattleEnemy>();
        Collider[] contacts = new Collider[32];

        internal static void Emit(BattleSession session, Material material)
        {
            var wave = new GameObject("Station shockwave").AddComponent<StationShockwave>();
            wave.game = session;
            wave.terrainBounds = session.ground.bounds;
            Bounds player = session.GetComponent<CharacterController>().bounds;
            var center = player.center;
            center.y = wave.GroundY(center, player.min.y);
            wave.transform.position = center;
            wave.height = player.size.y / 3f;
            wave.BuildMesh(material);
        }

        void BuildMesh(Material material)
        {
            mesh = new Mesh { name = "Station wavefront" };
            mesh.MarkDynamic();
            var uv = new Vector2[vertices.Length];
            var indices = new int[Sectors * (Rows - 1) * 6];
            for (int i = 0; i < Sectors; i++)
            {
                float angle = i * (Mathf.PI * 2f / Sectors);
                directions[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                int first = i * Rows, next = ((i + 1) % Sectors) * Rows;
                uv[first] = Vector2.zero;
                uv[first + 1] = new Vector2(0f, .5f);
                uv[first + 2] = new Vector2(0f, .65f);
                uv[first + 3] = Vector2.up;
                for (int row = 0; row < Rows - 1; row++)
                {
                    int t = (i * (Rows - 1) + row) * 6;
                    int a = first + row, b = next + row;
                    indices[t] = a;
                    indices[t + 1] = b;
                    indices[t + 2] = a + 1;
                    indices[t + 3] = a + 1;
                    indices[t + 4] = b;
                    indices[t + 5] = b + 1;
                }
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = indices;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            waveRenderer = gameObject.AddComponent<MeshRenderer>();
            waveRenderer.sharedMaterial = material;
            waveRenderer.receiveShadows = false;
            waveRenderer.shadowCastingMode = ShadowCastingMode.Off;
            waveRenderer.enabled = false;
        }

        void Update()
        {
            if (!game) { Destroy(gameObject); return; }
            if (!game.Playing) return;
            float previous = radius;
            radius = Mathf.Min(Reach, radius + WaveSpeed * Time.deltaTime);
            if (radius <= previous) return;
            PushCrossedEnemies(previous);
            DrawRing();
            if (radius >= Reach) Destroy(gameObject);
        }

        float GroundY(Vector3 at, float fallback)
        {
            var from = new Vector3(at.x, terrainBounds.max.y + 1f, at.z);
            return game.ground.Raycast(new Ray(from, Vector3.down), out var hit, terrainBounds.size.y + 2f)
                ? hit.point.y : fallback;
        }

        void DrawRing()
        {
            Vector3 center = transform.position;
            float inner = Mathf.Max(0f, radius - BandWidth);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Reach * .78f, Reach, radius));
            float crest = height * Mathf.SmoothStep(0f, 1f, radius / BandWidth);
            for (int i = 0; i < Sectors; i++)
            {
                Vector3 front = directions[i] * radius, back = directions[i] * inner;
                front.y = GroundY(center + front, center.y) - center.y + .035f;
                back.y = GroundY(center + back, center.y) - center.y + .035f;
                int j = i * Rows;
                vertices[j] = back;
                vertices[j + 1] = front;
                vertices[j + 2] = Vector3.Lerp(front, back, .10f) + Vector3.up * (.72f * crest);
                vertices[j + 3] = Vector3.Lerp(front, back, .24f) + Vector3.up * crest;
                colors[j] = colors[j + 1] = colors[j + 3] = new Color(1f, 1f, 1f, fade);
                colors[j + 2] = new Color(1f, 1f, 1f, .48f * fade);
            }
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.RecalculateBounds();
            waveRenderer.enabled = true;
        }

        void PushCrossedEnemies(float previous)
        {
            Vector3 origin = transform.position;
            var center = new Vector3(origin.x, terrainBounds.center.y + height / 2f, origin.z);
            var extents = new Vector3(radius, terrainBounds.extents.y + height / 2f + .1f, radius);
            int count = S.Infrastructure.PhysicsQuery.PhysicsQueryService.OverlapBox(
                center, extents, Quaternion.identity, 1 << BattleSession.EnemyLayer, ref contacts);

            for (int i = 0; i < count; i++)
            {
                Collider collider = contacts[i];
                if (!collider.TryGetComponent<BattleEnemy>(out var enemy) || pushed.Contains(enemy)) continue;
                Bounds bounds = collider.bounds;
                Vector3 closest = collider.ClosestPoint(new Vector3(origin.x, bounds.center.y, origin.z));
                Vector3 outward = bounds.center - origin;
                outward.y = 0f;
                Vector3 nearest = closest - origin;
                nearest.y = 0f;
                if (nearest.sqrMagnitude > radius * radius) continue;
                float farthest = new Vector2(Mathf.Abs(outward.x) + bounds.extents.x,
                    Mathf.Abs(outward.z) + bounds.extents.z).magnitude;
                if (farthest < previous - BandWidth) continue;
                float floor = GroundY(closest, origin.y);
                if (bounds.min.y > floor + height || bounds.max.y < floor) continue;
                pushed.Add(enemy);
                enemy.PushOutward(outward.sqrMagnitude > .0001f ? outward.normalized : game.transform.forward, PushDistance);
            }
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }
    }
}
