using UnityEngine;

namespace S.World
{
    // Each flame and its light share the same phase and displacement. No material instances.
    [DisallowMultipleComponent]
    public sealed class TavernFirelight : MonoBehaviour
    {
        [SerializeField] Renderer fireplace;
        [SerializeField] Light fireLight;
        [SerializeField] Renderer[] candles;
        [SerializeField] Camera audience;

        [SerializeField] Texture2D contacts;
        static readonly int Contacts = Shader.PropertyToID("_TavernContacts");
        static readonly int Fire = Shader.PropertyToID("_TavernFire");
        static readonly int Origin = Shader.PropertyToID("_TavernOrigin");
        static readonly int Wind = Shader.PropertyToID("_TavernWind");

        sealed class Source
        {
            public Renderer mesh;
            public Light lamp;
            public MaterialPropertyBlock properties;
            public Vector3 anchor;
            public float phase;
            public bool hearth;
        }

        Source[] sources;
        Vector3 savedPosition;
        Color savedColor;
        float savedIntensity, savedRange;
        float savedShadowStrength, savedShadowBias, savedShadowNormalBias;
        LightShadows savedShadows;
        LightRenderMode savedRenderMode;
        bool savedEnabled;

        void OnEnable()
        {
            if (sources != null || !fireplace || !fireLight || candles == null) return;
            Shader.SetGlobalTexture(Contacts, contacts ? contacts : Texture2D.blackTexture);
            savedPosition = fireLight.transform.position;
            savedColor = fireLight.color;
            savedIntensity = fireLight.intensity;
            savedRange = fireLight.range;
            savedShadowStrength = fireLight.shadowStrength;
            savedShadowBias = fireLight.shadowBias;
            savedShadowNormalBias = fireLight.shadowNormalBias;
            savedShadows = fireLight.shadows;
            savedRenderMode = fireLight.renderMode;
            savedEnabled = fireLight.enabled;
            ConfigureShadowLight(fireLight, .82f);
            sources = new Source[candles.Length + 1];
            sources[0] = Bind(fireplace, fireLight, true, 0);
            for (int i = 0; i < candles.Length; i++)
            {
                var renderer = candles[i];
                if (!renderer) continue;
                var lamp = new GameObject("Candle light " + (i + 1)).AddComponent<Light>();
                lamp.transform.SetParent(transform, false);
                lamp.type = LightType.Point;
                lamp.renderMode = LightRenderMode.ForcePixel;
                ConfigureShadowLight(lamp, .72f);
                sources[i + 1] = Bind(renderer, lamp, false, (i + 1) * 2.39996f);
            }
            Evaluate(Time.time);
        }

        static Source Bind(Renderer renderer, Light lamp, bool hearth, float phase)
        {
            // The hearth mesh is authored in hall coordinates. The candle variants share a 103 mm flame.
            Vector3 anchor = hearth ? new Vector3(13.35f, .415f, 4.16f)
                : new Vector3(0, renderer.localBounds.max.y - .103f, 0);
            return new Source { mesh = renderer, lamp = lamp, properties = new MaterialPropertyBlock(),
                anchor = anchor, phase = phase, hearth = hearth };
        }

        static void ConfigureShadowLight(Light lamp, float strength)
        {
            lamp.shadows = LightShadows.Soft;
            lamp.shadowStrength = strength;
            lamp.shadowBias = .04f;
            lamp.shadowNormalBias = .15f;
        }

        void LateUpdate() => Evaluate(Time.time);

        void Evaluate(float seconds)
        {
            if (sources == null) return;
            foreach (var source in sources)
            {
                if (source == null) continue;
                var mesh = source.mesh;
                var lamp = source.lamp;
                if (!lamp) continue;
                if (!mesh || !mesh.enabled || !mesh.gameObject.activeInHierarchy)
                {
                    lamp.enabled = false;
                    continue;
                }
                bool hearth = source.hearth;
                var anchor = mesh.transform.TransformPoint(source.anchor);
                float t = seconds + source.phase;
                float pulse = .48f * Mathf.Sin(t * 6.1f) + .32f * Mathf.Sin(t * 11.7f + 1.3f)
                    + .2f * Mathf.Sin(t * 19.4f + source.phase);
                float sway = .68f * Mathf.Sin(t * 3.7f) + .32f * Mathf.Sin(t * 9.1f + .8f);
                float cross = Mathf.Sin(t * 5.3f + .92f);
                float size = mesh.transform.lossyScale.y;
                var tip = new Vector3(sway * (hearth ? .135f : .022f),
                    pulse * (hearth ? .164f : .024f), cross * (hearth ? .061f : .013f)) * size;
                var block = source.properties;
                mesh.GetPropertyBlock(block);
                block.SetVector(Origin, anchor);
                block.SetVector(Fire, new Vector4(hearth ? 2 : 1, anchor.y, t, pulse));
                block.SetVector(Wind, new Vector4(tip.x, tip.y, tip.z, size));
                mesh.SetPropertyBlock(block);

                // Fade out the small additive passes beyond the adjacent tables.
                float distance = audience ? Vector3.Distance(audience.transform.position, anchor) : 0;
                float fade = hearth ? 1 : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(7, 12, distance));
                lamp.enabled = fade > .001f;
                if (!lamp.enabled) continue;
                lamp.transform.position = anchor + tip * .65f + (hearth
                    ? new Vector3(0, .48f, -.42f) : Vector3.up * (.064f * size));
                lamp.color = Color.Lerp(new Color(1f,.43f,.15f), new Color(1f,.73f,.36f), .5f + pulse * .5f);
                lamp.intensity = (hearth ? 2.79f : 1.91f) * (1 + pulse * .245f) * fade;
                lamp.range = (hearth ? 4.21f : 1.18f) * (1 + pulse * .075f);
            }
        }

        void OnDisable()
        {
            if (sources == null) return;
            foreach (var source in sources)
            {
                if (source == null) continue;
                if (source.mesh)
                {
                    var block = source.properties;
                    source.mesh.GetPropertyBlock(block);
                    block.SetVector(Origin, Vector4.zero);
                    block.SetVector(Fire, Vector4.zero);
                    block.SetVector(Wind, Vector4.zero);
                    source.mesh.SetPropertyBlock(block);
                }
                if (!source.hearth && source.lamp)
                {
                    source.lamp.enabled = false;
                    if (Application.isPlaying) Destroy(source.lamp.gameObject);
                    else DestroyImmediate(source.lamp.gameObject);
                }
            }
            sources = null;
            if (Shader.GetGlobalTexture(Contacts) == contacts)
                Shader.SetGlobalTexture(Contacts, Texture2D.blackTexture);
            if (!fireLight) return;
            fireLight.transform.position = savedPosition;
            fireLight.intensity = savedIntensity;
            fireLight.range = savedRange;
            fireLight.color = savedColor;
            fireLight.shadowStrength = savedShadowStrength;
            fireLight.shadowBias = savedShadowBias;
            fireLight.shadowNormalBias = savedShadowNormalBias;
            fireLight.shadows = savedShadows;
            fireLight.renderMode = savedRenderMode;
            fireLight.enabled = savedEnabled;
        }
    }
}
