using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    [RequireComponent(typeof(Camera))]
    public sealed class StartMenuChase : MonoBehaviour
    {
        [Serializable]
        struct Runner
        {
            public GameObject model;
            public AnimationClip stride;
            public float height, gap, lane, hover;
        }

        [SerializeField] Runner[] runners;
        [SerializeField] Transform arch;
        int stumblingRunner = -1;
        bool missedLastPass;
        int[] actorAtSlot;
        float downSeconds;
        readonly List<int> groundEnemies = new List<int>();
        const float FallSeconds = .22f, RiseSeconds = .36f, CatchSeconds = 2.35f;
        const float LookLeftSeconds = .55f, TurnRightSeconds = .28f;
        float StandAt => FallSeconds + downSeconds + RiseSeconds;
        float SprintAt => StandAt + LookLeftSeconds + TurnRightSeconds;
        [SerializeField] Material landscape;
        [SerializeField] Shader runnerShader;
        Material runnerMaterial;
        [SerializeField] float firstDelay = 2f, restSeconds = 10f, speed = 5.6f;
        // Parallel slices through the Rose hillside, ordered from near to far.
        [SerializeField] float roadZ, firstX, sampleSpacing;
        [SerializeField] float firstLane, laneSpacing;
        [SerializeField] int samplesPerLane;
        [SerializeField] float[] elevations;
        [SerializeField] int[] wakeRunners;

        Transform troupe;
        Transform[] bodies, motes;
        float[] footOffsets, proneOffsets, tumbleAngles;
        Mesh[] dustVariants;
        Mesh leaf;
        Material dustMaterial;
        MaterialPropertyBlock trailPalette;
        readonly MeshFilter[] dustFilters = new MeshFilter[DustCount];
        readonly MeshRenderer[] dustRenderers = new MeshRenderer[DustCount];
        static readonly int Tint = Shader.PropertyToID("_Color");
        const float DustLifetime = 2.26f, DustLifetimeVariation = .4f;
        Camera view;
        float elapsed;
        const float AuthoredStrideSpeed = 6.8f;
        const int DustCount = 31, LeafCount = 8;

        void Awake()
        {
            view = GetComponent<Camera>();
            runnerMaterial = new Material(runnerShader);
            var atlas = new MaterialPropertyBlock();
            troupe = new GameObject("Hillside chase").transform;
            troupe.SetParent(transform, false);
            bodies = new Transform[runners.Length];
            actorAtSlot = new int[runners.Length];
            footOffsets = new float[runners.Length];
            proneOffsets = new float[runners.Length];
            tumbleAngles = new float[runners.Length];
            for (int i = 0; i < runners.Length; i++)
            {
                Runner runner = runners[i];
                actorAtSlot[i] = i;
                if (i > 0 && runner.hover == 0f) groundEnemies.Add(i);
                var body = Instantiate(runner.model, troupe);
                if (!body.TryGetComponent<Animator>(out var animator)) animator = body.AddComponent<Animator>();
                animator.enabled = false;
                runner.stride.SampleAnimation(body, 0f);
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                foreach (var renderer in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    // Enemy ink fragments belong to the death animation only.
                    if (renderer.name == "InkBurst")
                        renderer.enabled = false;
                    else
                    {
                        skin = renderer;
                        atlas.SetTexture("_MainTex", renderer.sharedMaterial.mainTexture);
                        renderer.sharedMaterial = runnerMaterial;
                        renderer.SetPropertyBlock(atlas);
                    }
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                // Measure the posed body, excluding the imported animation culling bounds.
                var baked = new Mesh();
                skin.BakeMesh(baked);
                var toBody = body.transform.worldToLocalMatrix * skin.localToWorldMatrix;
                float low = float.MaxValue, high = float.MinValue, front = float.MinValue, back = float.MaxValue;
                foreach (var vertex in baked.vertices)
                {
                    Vector3 point = toBody.MultiplyPoint3x4(vertex);
                    float y = point.y;
                    front = Mathf.Max(front, point.z);
                    back = Mathf.Min(back, point.z);
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
                Destroy(baked);
                float scale = runner.height / Mathf.Max(.01f, high - low);
                bodies[i] = body.transform;
                bodies[i].localScale = Vector3.one * scale;
                footOffsets[i] = .035f - low * scale;
                proneOffsets[i] = .035f + front * scale;
                // A squat creature rolls onto its shell; a tall one pitches forward.
                tumbleAngles[i] = front - back > 1.25f * (high - low) ? 156f : 83f;
            }

            dustVariants = CreateDustVariants();
            leaf = TrailMesh("Folded chase leaf", new Vector3[] {
                new(-.55f,-.12f), new(-.18f,.16f), new(.19f,.2f), new(.57f,.08f), new(.12f,-.15f), new(-.22f,-.17f)
            }, true);
            dustMaterial = new Material(landscape) { name = "Fading chase dust", renderQueue = (int)RenderQueue.Transparent };
            dustMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            dustMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            dustMaterial.SetInt("_ZWrite", 0);
            trailPalette = new MaterialPropertyBlock();
            trailPalette.SetVector("_NightRamp", new Vector4(.37f, .76f, 0, 0));
            trailPalette.SetColor("_NightLight", new Color(.65f, .37f, .66f));
            motes = new Transform[DustCount + LeafCount];
            for (int i = 0; i < motes.Length; i++)
            {
                bool isLeaf = i >= DustCount;
                var obj = new GameObject(isLeaf ? "Tumbling leaf" : "Dust puff");
                obj.transform.SetParent(troupe, false);
                var filter = obj.AddComponent<MeshFilter>();
                filter.sharedMesh = isLeaf ? leaf : dustVariants[i % dustVariants.Length];
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = isLeaf ? landscape : dustMaterial;
                if (!isLeaf)
                {
                    dustFilters[i] = filter;
                    dustRenderers[i] = renderer;
                }
                renderer.SetPropertyBlock(trailPalette);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                motes[i] = obj.transform;
            }
        }

        void OnEnable()
        {
            elapsed = -firstDelay;
            stumblingRunner = -1;
            troupe.gameObject.SetActive(false);
        }

        void OnDisable() => troupe.gameObject.SetActive(false);

        // Route coordinates follow the centre of the shot. At the gate we use its
        // actual world-space normal so the runners cross between the two pillars.
        float GateWeight(float x)
        {
            float distance = Mathf.Abs(x - arch.position.x);
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.3f, 13f, distance));
        }

        Vector3 Ground(float x, float lane, float gateWeight, float side)
        {
            float depth = roadZ - view.transform.position.z;
            float spreadX = x + (x - view.transform.position.x) * lane / depth;
            float gateLane = arch.position.z - roadZ + (x - arch.position.x) * arch.forward.z / arch.forward.x
                + side;
            x = Mathf.Lerp(spreadX, x, gateWeight);
            lane = Mathf.Lerp(lane, gateLane, gateWeight);
            int laneCount = elevations.Length / samplesPerLane;
            float column = Mathf.Clamp((x - firstX) / sampleSpacing, 0, samplesPerLane - 1);
            float row = Mathf.Clamp((lane - firstLane) / laneSpacing, 0, laneCount - 1);
            int left = Mathf.Min((int)column, samplesPerLane - 2);
            int near = Mathf.Min((int)row, laneCount - 2);
            int a = near * samplesPerLane + left;
            int b = a + samplesPerLane;
            float nearY = Mathf.Lerp(elevations[a], elevations[a + 1], column - left);
            float farY = Mathf.Lerp(elevations[b], elevations[b + 1], column - left);
            return new Vector3(x, Mathf.Lerp(nearY, farY, row - near), roadZ + lane);
        }

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < 0f) return;
            // Include the full trail in the exit margin, also for ultrawide windows.
            float halfWidth = (roadZ - view.transform.position.z + 3f)
                * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) * view.aspect;
            float distance = speed * elapsed;
            float head = -halfWidth - 1.5f + distance;
            bool regrouped = stumblingRunner < 0 || StumbleAge(head) >= SprintAt + CatchSeconds;
            if (head > halfWidth + runners[runners.Length - 1].gap + speed * (DustLifetime + DustLifetimeVariation) + 3f && regrouped)
            {
                troupe.gameObject.SetActive(false);
                elapsed = -restSeconds;
                return;
            }
            if (!troupe.gameObject.activeSelf) BeginPass();
            for (int i = 0; i < runners.Length; i++)
            {
                Runner runner = runners[i];
                int actor = actorAtSlot[i];
                float x = RunnerX(head, i, out float prone);
                float strideTime = (distance + x - (head - runner.gap)) / AuthoredStrideSpeed;
                float phase = strideTime * (1.22f + .09f * (i % 5)) + i * .27f;
                AnimationClip stride = runners[actor].stride;
                stride.SampleAnimation(bodies[actor].gameObject, Mathf.Repeat(phase, stride.length));
                float throat = GateWeight(x);
                float side = PassingOffset(head, i, x, prone);
                Vector3 ground = Ground(x, runner.lane, throat, side);
                Vector3 ahead = Ground(x + .15f, runner.lane, GateWeight(x + .15f), side);
                Quaternion facing = Quaternion.LookRotation(ahead - ground);
                if (i == stumblingRunner)
                {
                    float age = StumbleAge(head);
                    float lookLeft = Mathf.SmoothStep(0f, 1f, (age - StandAt + RiseSeconds) / RiseSeconds);
                    float turnRight = Mathf.SmoothStep(0f, 1f, (age - StandAt - LookLeftSeconds) / TurnRightSeconds);
                    facing = Quaternion.AngleAxis(180f * lookLeft * (1f - turnRight), Vector3.up) * facing;
                }
                float altitude = FlightHeight(runner.hover, i, elapsed, x);
                if (runner.hover > 0f) altitude = Mathf.Lerp(altitude, Mathf.Clamp(runner.hover, .75f, 1.45f), throat);
                float pitch = prone * tumbleAngles[actor];
                float angle = pitch * Mathf.Deg2Rad;
                float contact = footOffsets[actor] - (pitch > 90f ? runners[actor].height : 0f);
                float support = contact * Mathf.Cos(angle) + proneOffsets[actor] * Mathf.Sin(angle);
                bodies[actor].SetPositionAndRotation(ground + Vector3.up * (support + altitude),
                    facing * Quaternion.AngleAxis(pitch, Vector3.right));
            }
            DrawWake(head);
        }

        void BeginPass()
        {
            // Slots own the route. Each pooled actor keeps its mesh, stride and fall measurements.
            ShuffleGroundActors();
            stumblingRunner = -1;
            if (groundEnemies.Count > 0)
            {
                if (missedLastPass || UnityEngine.Random.value < .30f)
                {
                    stumblingRunner = groundEnemies[UnityEngine.Random.Range(0, groundEnemies.Count)];
                    downSeconds = UnityEngine.Random.Range(3f, 5f);
                }
                missedLastPass = stumblingRunner < 0;
            }
            troupe.gameObject.SetActive(true);
        }

        void ShuffleGroundActors()
        {
            if (groundEnemies.Count < 2) return;
            int front = groundEnemies[0];
            GameObject previousLead = runners[actorAtSlot[front]].model;
            for (int i = groundEnemies.Count - 1; i > 0; i--)
            {
                int a = groundEnemies[i];
                int b = groundEnemies[UnityEngine.Random.Range(0, i + 1)];
                (actorAtSlot[a], actorAtSlot[b]) = (actorAtSlot[b], actorAtSlot[a]);
            }
            if (runners[actorAtSlot[front]].model != previousLead) return;
            foreach (int slot in groundEnemies)
            {
                if (runners[actorAtSlot[slot]].model == previousLead) continue;
                (actorAtSlot[slot], actorAtSlot[front]) = (actorAtSlot[front], actorAtSlot[slot]);
                break;
            }
        }

        // Limit the extra fore-aft spacing at the opening to a tenth of a full single-file queue.
        float GateGap(int index) => index == 0 ? 0f :
            Mathf.Lerp(runners[index].gap, runners[1].gap + (index - 1) * 1.32f, .1f);

        // The rest point is on the approach side, projected at the foot of the left pillar.
        float FallStartX => arch.TransformPoint(new Vector3(0f, 0f, -3.35f)).x - speed * FallSeconds * .5f;
        float StumbleAge(float head) => (head - GateGap(stumblingRunner) - FallStartX) / speed;

        float RunnerX(float head, int index, out float prone)
        {
            float x = head - runners[index].gap;
            float queueGap = GateGap(index);
            float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-15f, -5f, x - arch.position.x));
            float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 12f, head - queueGap - arch.position.x));
            x -= (queueGap - runners[index].gap) * approach * (1f - release);
            prone = 0f;
            if (index != stumblingRunner) return x;

            float age = StumbleAge(head);
            if (age <= 0f) return x;
            float riseAt = FallSeconds + downSeconds;
            float fall = Mathf.Clamp01(age / FallSeconds);
            prone = Mathf.SmoothStep(0f, 1f, fall) * (1f - Mathf.SmoothStep(0f, 1f, (age - riseAt) / RiseSeconds));
            // Brake into the tumble, hold at the threshold, then smoothly close the gap.
            float stopX = FallStartX + speed * FallSeconds * (fall - .5f * fall * fall);
            return Mathf.Lerp(stopX, x, Mathf.SmoothStep(0f, 1f, (age - SprintAt) / CatchSeconds));
        }

        float PassingOffset(float head, int index, float x, float prone)
        {
            // Keep the flyers' full wingspan centred in the opening.
            if (runners[index].hover > 0f) return 0f;
            float lane = Mathf.Clamp(runners[index].lane * .13f, -.42f, .42f);
            if (stumblingRunner < 0) return lane;
            float age = StumbleAge(head);
            if (index == stumblingRunner)
            {
                float shoulder = age < FallSeconds ? prone : 1f - Mathf.SmoothStep(0f, 1f, (age - SprintAt) / RiseSeconds);
                return Mathf.Lerp(lane, -.75f, shoulder);
            }
            float down = Mathf.SmoothStep(0f, 1f, age / FallSeconds)
                * (1f - Mathf.SmoothStep(0f, 1f, (age - SprintAt) / RiseSeconds));
            return Mathf.Lerp(lane, .68f, down * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(x - (FallStartX + speed * FallSeconds * .5f)) / 3f)));
        }

        static float FlightHeight(float cruiseHeight, int index, float seconds, float routeX)
        {
            if (cruiseHeight <= 0f) return 0f;

            // Higher flyers glide in longer arcs; a smaller, faster lift breaks up the rhythm.
            float phase = index * 2.4f;
            float glidePeriod = 1.65f + .8f * cruiseHeight;
            float glide = Mathf.Sin(seconds * (2f * Mathf.PI / glidePeriod) + phase);
            float lift = Mathf.Sin(seconds * (4.7f + .3f * cruiseHeight) - phase);
            float excursion = Mathf.Min(cruiseHeight * .65f, .92f);
            float height = cruiseHeight + excursion * (.76f * glide + .24f * lift);

            // Settle into the hollow behind the right-hand ridge in world space.
            float behindRidge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 24f, routeX));
            return Mathf.Lerp(height, cruiseHeight * .68f, behindRidge);
        }

        void DrawWake(float head)
        {
            for (int i = 0; i < motes.Length; i++)
            {
                bool isLeaf = i >= DustCount;
                int source = wakeRunners[i % wakeRunners.Length];
                float variation = Mathf.Sin(i * 2.4f);
                float lifetime = isLeaf ? 1.43f + .15f * variation : DustLifetime + DustLifetimeVariation * variation;
                float cycle = elapsed / lifetime + i * .381966f;
                float age = Mathf.Repeat(cycle, 1f);
                float arc = Mathf.Sin(age * Mathf.PI);
                float birthHead = head - speed * age * lifetime;
                float birthX = RunnerX(birthHead, source, out float prone) - .45f;
                Vector3 pos = Ground(birthX, runners[source].lane, GateWeight(birthX),
                    PassingOffset(birthHead, source, birthX, prone));
                float roll = age * 6.28f + i;
                pos.x -= age * (isLeaf ? .85f : .45f);
                pos.y += .10f + (isLeaf ? (1.60f + .32f * variation) * arc : (1.24f + .45f * variation) * age) + .09f * arc * Mathf.Sin(roll);
                pos.z += .25f * arc * Mathf.Cos(roll);
                motes[i].SetPositionAndRotation(pos, isLeaf
                    ? Quaternion.Euler(45f * Mathf.Sin(roll), 30f * Mathf.Cos(roll), roll * 65f)
                    : Quaternion.Euler(0, 0, 9f * Mathf.Sin(roll)));
                float size = isLeaf ? .48f : 1.4f * (2.12f + .56f * variation);
                float growth = Mathf.Sqrt(Mathf.Max(0f, arc));
                if (!isLeaf)
                {
                    int variant = (i + Mathf.FloorToInt(cycle)) % dustVariants.Length;
                    Mesh mesh = dustVariants[variant];
                    if (dustFilters[i].sharedMesh != mesh) dustFilters[i].sharedMesh = mesh;
                    // Swell at lift-off, then disperse in place through alpha.
                    growth = Mathf.SmoothStep(0f, 1f, age / .22f) * (1f + .14f * age);
                    float opacity = 1f - Mathf.SmoothStep(0f, 1f, (age - .48f) / .52f);
                    trailPalette.SetColor(Tint, new Color(1f, 1f, 1f, opacity));
                    dustRenderers[i].SetPropertyBlock(trailPalette);
                }
                bool stopped = source == stumblingRunner && StumbleAge(birthHead) >= FallSeconds && StumbleAge(birthHead) <= SprintAt;
                motes[i].localScale = stopped ? Vector3.zero : Vector3.one * (size * growth * (1f - prone));
            }
        }

        static Mesh[] CreateDustVariants()
        {
            return new[] {
                TrailMesh("Scalloped puff", new Vector3[] {
                    new(-.62f,0), new(-.54f,.19f), new(-.31f,.22f), new(-.22f,.37f), new(.04f,.42f),
                    new(.21f,.31f), new(.23f,.2f), new(.44f,.23f), new(.60f,.10f), new(.57f,-.05f), new(.23f,-.15f), new(-.35f,-.16f)
                }),
                TrailMesh("Low dust bank", new Vector3[] {
                    new(-.78f,-.04f), new(-.69f,.11f), new(-.48f,.17f), new(-.31f,.13f), new(-.16f,.25f),
                    new(.12f,.28f), new(.28f,.16f), new(.5f,.19f), new(.74f,.02f), new(.43f,-.11f), new(-.39f,-.14f)
                }),
                TrailMesh("Rolling puff", new Vector3[] {
                    new(-.44f,-.06f), new(-.50f,.11f), new(-.41f,.29f), new(-.23f,.34f), new(-.18f,.49f),
                    new(.03f,.56f), new(.24f,.47f), new(.30f,.25f), new(.43f,.14f), new(.39f,-.04f), new(.14f,-.19f), new(-.24f,-.16f)
                }),
                TrailMesh("Wind-swept wisp", new Vector3[] {
                    new(-.82f,.20f), new(-.53f,.22f), new(-.27f,.15f), new(.02f,.23f), new(.21f,.33f),
                    new(.44f,.29f), new(.56f,.12f), new(.46f,-.07f), new(.15f,-.13f), new(-.26f,-.06f), new(-.55f,.09f)
                })
            };
        }

        static Vector3[] RoundDustOutline(Vector3[] corners)
        {
            // Adjacent quadratic arcs share an edge midpoint and tangent.
            const int steps = 6;
            var ring = new Vector3[corners.Length * steps];
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 corner = corners[i];
                Vector3 start = (corners[(i + corners.Length - 1) % corners.Length] + corner) * .5f;
                Vector3 end = (corner + corners[(i + 1) % corners.Length]) * .5f;
                for (int step = 0; step < steps; step++)
                {
                    float t = step / (float)steps;
                    float u = 1f - t;
                    ring[i * steps + step] = u * u * start + 2f * u * t * corner + t * t * end;
                }
            }
            return ring;
        }

        static Mesh TrailMesh(string name, Vector3[] outline, bool isLeaf = false)
        {
            Vector3[] rim = null;
            if (!isLeaf)
            {
                outline = RoundDustOutline(outline);
                rim = new Vector3[outline.Length];
                // About one screen pixel at full puff size in the menu shot.
                const float featherWidth = .022f;
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector3 tangent = outline[(i + 1) % outline.Length]
                        - outline[(i + outline.Length - 1) % outline.Length];
                    Vector3 outward = new Vector3(-tangent.y, tangent.x, 0f).normalized;
                    rim[i] = outline[i] + outward * featherWidth;
                }
            }

            int verticesPerEdge = isLeaf ? 3 : 5;
            int indicesPerEdge = isLeaf ? 3 : 9;
            var vertices = new Vector3[outline.Length * verticesPerEdge];
            var colors = new Color32[vertices.Length];
            var indices = new int[outline.Length * indicesPerEdge];
            for (int i = 0; i < outline.Length; i++)
            {
                int next = (i + 1) % outline.Length;
                int j = i * verticesPerEdge;
                int k = i * indicesPerEdge;
                vertices[j] = new Vector3(0, -.025f, -.04f);
                vertices[j + 1] = outline[i];
                vertices[j + 2] = outline[next];
                bool top = outline[i].y + outline[next].y > .02f;
                Color32 color = isLeaf
                    ? (top ? new Color32(222,131,137,255) : new Color32(178,94,116,255))
                    : (top ? new Color32(247,187,167,255) : new Color32(230,157,151,255));
                colors[j] = colors[j + 1] = colors[j + 2] = color;
                indices[k] = j;
                indices[k + 1] = j + 1;
                indices[k + 2] = j + 2;
                if (isLeaf) continue;

                vertices[j + 3] = rim[i];
                vertices[j + 4] = rim[next];
                color.a = 0;
                colors[j + 3] = colors[j + 4] = color;
                indices[k + 3] = j + 1;
                indices[k + 4] = j + 3;
                indices[k + 5] = j + 4;
                indices[k + 6] = j + 1;
                indices[k + 7] = j + 4;
                indices[k + 8] = j + 2;
            }
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            return mesh;
        }

        void OnDestroy()
        {
            if (runnerMaterial) Destroy(runnerMaterial);
            if (dustMaterial) Destroy(dustMaterial);
            if (dustVariants != null)
                foreach (Mesh mesh in dustVariants) Destroy(mesh);
            if (leaf) Destroy(leaf);
        }
    }
}
