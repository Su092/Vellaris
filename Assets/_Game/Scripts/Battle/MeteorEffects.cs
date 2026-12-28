using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Each pooled cast owns its warning, flight visuals and five non-damaging impact pieces.
    internal sealed class MeteorEffects
    {
        readonly List<Cast> pool = new List<Cast>();
        readonly BattleSession game;
        readonly GameObject source;
        readonly Mesh sphere;
        readonly Material ink;
        internal MeteorEffects(BattleSession session, GameObject prefab, Mesh ball, Shader shader)
        {
            game = session;
            source = prefab;
            sphere = ball;
            ink = new Material(shader) { name = "Meteor accents" };
        }

        internal Cast Begin(Vector3 point, float radius, float height, int variant)
        {
            Cast item = null;
            foreach (var c in pool) if (c.Idle) { item = c; break; }
            if (item == null) { item = new Cast(this); pool.Add(item); }
            item.Start(point, radius, height, variant);
            return item;
        }

        internal void Tick(float dt, bool finished)
        {
            foreach (var c in pool)
                if (!c.Idle) c.Tick(dt, finished);
        }

        internal void Dispose()
        {
            foreach (var c in pool) c.Dispose();
            Object.Destroy(ink);
        }

        internal sealed class Cast
        {
            const int Steps = 80;
            static readonly int State = Shader.PropertyToID("_Meteor");
            readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            readonly MeteorEffects owner;
            readonly GameObject root;
            readonly MeshRenderer fruit, dot, flash;
            readonly MeshRenderer[] pieces = new MeshRenderer[5];
            readonly Vector3[] landing = new Vector3[5];
            readonly LineRenderer ring, trail;
            readonly Vector3[] circle = new Vector3[Steps+1];
            Vector3 centre;
            float size, radius, timer, distance, spin, tilt, lastHeight;
            bool bursting;
            internal bool Idle => !root.activeSelf;

            Transform Child(string label)
            {
                var node = new GameObject(label);
                node.transform.SetParent(root.transform, false);
                return node.transform;
            }

            static void Configure(Renderer renderer, Material material)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            MeshRenderer Model(string name, Mesh mesh, Material material)
            {
                var node = Child(name).gameObject;
                node.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.AddComponent<MeshRenderer>();
                Configure(renderer, material);
                return renderer;
            }

            LineRenderer Stroke(string name, int count)
            {
                var line = Child(name).gameObject.AddComponent<LineRenderer>();
                Configure(line, owner.ink);
                line.useWorldSpace = true;
                line.textureMode = LineTextureMode.Stretch;
                line.positionCount = count;
                return line;
            }

            void Paint(Renderer surface, float mode, float t)
            {
                properties.SetVector(State, new Vector4(mode, t, 0f, 0f));
                surface.SetPropertyBlock(properties);
            }

            internal Cast(MeteorEffects fx)
            {
                owner = fx;
                root = new GameObject("Meteor");
                root.transform.SetParent(fx.game.ground.transform, false);
                var asset = fx.source;
                var glaze = asset.GetComponent<MeshRenderer>().sharedMaterial;
                fruit = Model("陨星", asset.GetComponent<MeshFilter>().sharedMesh, glaze);
                for (int i = 0; i < pieces.Length; i++)
                {
                    var part = asset.transform.GetChild(i);
                    pieces[i] = Model(part.name, part.GetComponent<MeshFilter>().sharedMesh, glaze);
                }
                ring = Stroke("陨星预警", Steps+1);
                trail = Stroke("Meteor tail", 2);
                dot = Model("Meteor centre", fx.sphere, fx.ink);
                flash = Model("Meteor contact", fx.sphere, fx.ink);
                Paint(dot, 2, 0f);
                Paint(trail, 1, 0f);
            }

            internal void Start(Vector3 point, float extent, float height, int variant)
            {
                centre = point;
                radius = extent;
                distance = lastHeight = height;
                size = .26f * radius * (1f + .085f * variant);
                spin = variant < 0 ? -205f : variant > 0 ? 275f : 150f;
                tilt = 19f * variant;
                timer = 0f;
                bursting = false;
                root.SetActive(true);
                foreach (var piece in pieces) piece.enabled = false;
                flash.enabled = false;
                ring.gameObject.SetActive(true);
                trail.enabled = dot.enabled = fruit.enabled = true;
                fruit.transform.localScale = Vector3.one * size;
                dot.transform.position = point + Vector3.up * .19f;
                // The range remains fixed in XZ. Only change the elevation to follow the ground.
                for (int i = 0; i < Steps; i++)
                {
                    float a = i * (2f * Mathf.PI / Steps);
                    var edge = point + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * extent;
                    circle[i] = owner.game.GroundBelow(edge) + Vector3.up * .16f;
                }
                circle[Steps] = circle[0];
                ring.SetPositions(circle);
                trail.widthMultiplier = size * .91f;
                Move(point + Vector3.up * height);
            }

            internal void Move(Vector3 position)
            {
                float h = position.y - centre.y;
                float t = 1f - Mathf.Clamp01(h / Mathf.Max(distance, .001f));
                fruit.transform.SetPositionAndRotation(position,
                    Quaternion.Euler(tilt * Mathf.Sin(t * Mathf.PI),
                        spin * (t + tilt * .016f * t * (1f - t)), tilt * (1f - .6f * t)));
                var cap = position + Vector3.up * (.73f * size);
                trail.SetPosition(0, cap);
                trail.SetPosition(1, cap + Vector3.up * (size * Mathf.Lerp(.3f, 3.75f, Mathf.SmoothStep(0f, 1f, t * 3f))));
                ring.widthMultiplier = .175f + .073f * t * t;
                Paint(ring, 0, t);
                Paint(trail, 1, t);
                if (h > .001f && lastHeight > h)
                {
                    float speed = (lastHeight - h) / Mathf.Max(.00001f, Time.deltaTime);
                    owner.game.AmmoArt.Brush.MeteorFront(position, size, speed, distance - h);
                    float approach = Mathf.Clamp01(1f - h / (3.2f * size));
                    if (approach > 0)
                        owner.game.AmmoArt.Gusts?.Hold(this, centre, radius*.58f, .70f*approach*approach);
                }
                lastHeight = h;
                dot.transform.localScale = new Vector3(.52f, .19f, .52f) * (1f - .5f*t);
            }

            internal void End(bool hit)
            {
                ring.gameObject.SetActive(false);
                trail.enabled = dot.enabled = fruit.enabled = false;
                if (!hit) { root.SetActive(false); return; }
                bursting = true;
                flash.enabled = true;
                flash.transform.position = centre + Vector3.up * .18f;
                for (int i = 0; i < pieces.Length; i++)
                {
                    bool leaf = i >= 3;
                    float angle = leaf ? (i == 3 ? -82f : 79f) : i * 120f;
                    var axis = Quaternion.Euler(0f, angle, 0) * Vector3.forward;
                    landing[i] = owner.game.GroundBelow(centre + axis * (radius * (leaf ? .42f : .57f)));
                    pieces[i].enabled = true;
                }
                Burst();
            }

            void Burst()
            {
                float pulse = Mathf.Clamp01(timer / .155f);
                flash.enabled = pulse < 1f;
                float span = radius * Mathf.Lerp(.22f, 1.62f, 1f - (1f-pulse)*(1f-pulse));
                flash.transform.localScale = new Vector3(span, .32f * (1f-pulse), span);
                Paint(flash, 3, pulse);
                owner.game.AmmoArt.Brush.Burst(centre, radius, timer / .31f);
                for (int i = 0; i < pieces.Length; i++)
                {
                    bool leaf = i >= 3;
                    float t = Mathf.Clamp01(timer / (leaf ? .51f + .045f*(i-3) : .325f + .026f*i));
                    if (t >= 1f) { pieces[i].enabled = false; continue; }
                    float travel = t * (1.58f - .58f*t);
                    float arc = 4f*t*(1f-t);
                    float scale = size * (leaf ? 1f : 1f - .20f * arc) * (1f - Mathf.SmoothStep(0f, 1f, (t-.55f)/.45f));
                    var path = landing[i] - centre;
                    var axis = Vector3.Cross(Vector3.up, path).normalized;
                    float angle = leaf ? 38f*Mathf.Sin(t*8f) : (105f+14f*i)*travel;
                    var spin = Quaternion.AngleAxis(angle, axis) * Quaternion.Euler(0f, (leaf ? 250f : 68f)*t, 0f);
                    var pos = centre + path * travel + Vector3.up * (size * ((leaf ? 1.64f : .94f)*arc + .48f*(1f-t)));
                    if (leaf) pos += axis * (.34f * size * Mathf.Sin(t*7f) * arc);
                    var node = pieces[i].transform;
                    node.SetPositionAndRotation(pos, spin);
                    node.localScale = Vector3.one * scale;
                }
            }

            internal void Tick(float dt, bool finished)
            {
                if (!bursting) return;
                timer += dt;
                if (finished || timer >= .56f) { root.SetActive(false); return; }
                if (dt > 0f) Burst();
            }

            internal void Dispose() { if (root) Object.Destroy(root); }
        }
    }
}
