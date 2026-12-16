using S.Battle;
using UnityEngine;

namespace S.UI
{
    public sealed class StartRoomPortal : MonoBehaviour
    {
        [SerializeField] Transform core;
        [SerializeField] Transform[] rings;
        [SerializeField, Min(.1f)] float interactionRadius = 1.4f;
        BattlePlayerView player;
        Vector3[] restPositions;
        Quaternion[] restRotations;
        bool loading;
        string loadError;
        public string LoadError => loadError;

        void Awake()
        {
            restPositions = new Vector3[rings.Length];
            restRotations = new Quaternion[rings.Length];
            for (int i = 0; i < rings.Length; i++)
            {
                restPositions[i] = rings[i].localPosition;
                restRotations[i] = rings[i].localRotation;
            }
        }

        void Start() => player = Camera.main.GetComponentInParent<BattlePlayerView>();

        void Update()
        {
            for (int i = 0; i < rings.Length; i++)
            {
                float phase = Time.time * (1.05f + .38f * i) + 2.2f * i;
                float lift = Mathf.Sin(phase);
                float sway = Mathf.Sin(phase * .72f + i);
                rings[i].localPosition = restPositions[i] + new Vector3(.021f * sway, .045f * lift, .027f * Mathf.Cos(phase));
                rings[i].localRotation = restRotations[i] * Quaternion.Euler(3f * sway, 5f * lift, 2.8f * Mathf.Cos(phase * .85f));
            }
        }

        internal bool CanInteract()
        {
            if (loading || !player) return false;
            Vector3 offset = player.EyePosition - core.position;
            return Mathf.Abs(offset.y) <= 2f && offset.x * offset.x + offset.z * offset.z <= interactionRadius * interactionRadius;
        }

        public bool TryInteract()
        {
            if (!CanInteract()) return false;
            loading = true;
            try
            {
                S.AppServices.RunContext.Begin();
                return true;
            }
            catch (System.Exception ex)
            {
                loading = false;
                loadError = ex.Message;
                Debug.LogError(loadError);
                return false;
            }
        }
    }
}
