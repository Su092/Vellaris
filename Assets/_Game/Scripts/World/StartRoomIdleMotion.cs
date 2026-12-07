using System;
using UnityEngine;

namespace S.World
{
    // Parts in a group are siblings. Rotate their saved poses about the same
    // parent-space hinge so attachments stay seated on the moving stem or cord.
    public sealed class StartRoomIdleMotion : MonoBehaviour
    {
        [Serializable]
        sealed class Group
        {
            public string label;
            public Transform[] parts;
            public Vector3 hinge;
            public Vector3 degrees;
            public float swell;
            [Min(.01f)] public float duration;
            public float delay;
            public float swings;

            Vector3[] offsets;
            Quaternion[] rotations;
            Vector3[] scales;

            public void Capture()
            {
                offsets = new Vector3[parts.Length];
                rotations = new Quaternion[parts.Length];
                scales = new Vector3[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    offsets[i] = parts[i].localPosition - hinge;
                    rotations[i] = parts[i].localRotation;
                    scales[i] = parts[i].localScale;
                }
            }

            public void Sample(float seconds)
            {
                float phase = (seconds - delay) * (2f * Mathf.PI / Mathf.Max(.01f, duration));
                float wave = Mathf.Sin(swings * phase);
                Quaternion turn = Quaternion.Euler(degrees * wave);
                float size = 1f + swell * .5f * (1f - Mathf.Cos(phase));
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i].SetLocalPositionAndRotation(hinge + turn * (size * offsets[i]), turn * rotations[i]);
                    if (swell != 0f) parts[i].localScale = size * scales[i];
                }
            }
        }

        [SerializeField] Group[] groups;
        void Awake()
        {
            foreach (var group in groups) group.Capture();
        }

        void Update()
        {
            foreach (var group in groups) group.Sample(Time.timeSinceLevelLoad);
        }
    }
}
