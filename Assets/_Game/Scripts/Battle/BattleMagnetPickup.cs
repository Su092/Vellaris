using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed class BattleMagnetPickup : FloatingBattlePickup
    {
        internal static ObjectPool<BattleMagnetPickup> CreatePool() => new ObjectPool<BattleMagnetPickup>(
            () => new GameObject("磁铁").AddComponent<BattleMagnetPickup>(),
            item => item.gameObject.SetActive(true), item => item.gameObject.SetActive(false),
            item => Destroy(item.gameObject), maxSize: 8);

        internal static void Drop(BattleSession owner, Vector3 position)
        {
            var magnet = owner.ObjectFactory.Magnets.Get();
            magnet.Place(owner, position);
            if (!magnet.TryGetComponent<LineRenderer>(out _)) magnet.BuildHorseshoe(owner.GuideMaterial);
        }

        void BuildHorseshoe(Material material)
        {
            var line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.alignment = LineAlignment.TransformZ;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startWidth = line.endWidth = .26f;
            line.positionCount = 17;
            line.SetPosition(0, new Vector3(-.19f, .24f));
            line.SetPosition(1, new Vector3(-.19f, .15f));
            for (int i = 0; i <= 12; i++)
            {
                float angle = i * Mathf.PI / 12f;
                line.SetPosition(i + 2, new Vector3(-.19f * Mathf.Cos(angle), -.04f - .19f * Mathf.Sin(angle)));
            }
            line.SetPosition(15, new Vector3(.19f, .15f));
            line.SetPosition(16, new Vector3(.19f, .24f));
            var gradient = new Gradient();
            gradient.SetKeys(new[]
            {
                new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, .08f),
                new GradientColorKey(new Color32(255, 44, 80, 255), .1f),
                new GradientColorKey(new Color32(255, 44, 80, 255), .48f),
                new GradientColorKey(new Color32(39, 171, 255, 255), .52f),
                new GradientColorKey(new Color32(39, 171, 255, 255), .9f),
                new GradientColorKey(Color.white, .92f), new GradientColorKey(Color.white, 1f)
            }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            line.colorGradient = gradient;
        }

        void LateUpdate() => transform.rotation = Session.eyes.transform.rotation * Quaternion.Euler(0, 0, -18f);

        protected override void CollectAndRelease()
        {
            if (!PulledByMagnet) Session.ActivateMagnet();
            Session.ObjectFactory.Magnets.Release(this);
        }
    }
}
