using System;
using System.Collections.Generic;
using UnityEngine;

namespace S.Infrastructure.PhysicsQuery
{
    public static class PhysicsQueryService
    {
        static readonly Stack<Collider[]> colliderBuffers = new Stack<Collider[]>(4);
        static readonly Stack<RaycastHit[]> hitBuffers = new Stack<RaycastHit[]>(4);

        public readonly struct ColliderBufferScope : IDisposable
        {
            public readonly Collider[] Buffer;
            public readonly int Count;

            internal ColliderBufferScope(Collider[] buffer, int count)
            {
                Buffer = buffer;
                Count = count;
            }

            public void Dispose()
            {
                if (Buffer == null) return;
                Array.Clear(Buffer, 0, Count);
                colliderBuffers.Push(Buffer);
            }
        }

        public readonly struct HitBufferScope : IDisposable
        {
            public readonly RaycastHit[] Buffer;
            public readonly int Count;

            internal HitBufferScope(RaycastHit[] buffer, int count)
            {
                Buffer = buffer;
                Count = count;
            }

            public void Dispose()
            {
                if (Buffer == null) return;
                Array.Clear(Buffer, 0, Count);
                hitBuffers.Push(Buffer);
            }
        }

        static Collider[] RentColliders() => colliderBuffers.Count > 0 ? colliderBuffers.Pop() : new Collider[64];
        static RaycastHit[] RentHits() => hitBuffers.Count > 0 ? hitBuffers.Pop() : new RaycastHit[32];

        // Caller-owned storage is reused by the subsequent sweep.
        public static int OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion rotation,
            int mask, ref Collider[] buffer)
        {
            if (buffer == null || buffer.Length == 0) buffer = new Collider[16];
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(center, halfExtents, buffer, rotation,
                       mask, QueryTriggerInteraction.Ignore)) == buffer.Length)
                Array.Resize(ref buffer, buffer.Length * 2);
            return count;
        }

        public static ColliderBufferScope OverlapSphere(Vector3 center, float radius, int layerMask,
            QueryTriggerInteraction trigger = QueryTriggerInteraction.Ignore)
        {
            var buf = RentColliders();
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(center, radius, buf, layerMask, trigger)) == buf.Length)
                Array.Resize(ref buf, buf.Length * 2);
            return new ColliderBufferScope(buf, count);
        }

        public static ColliderBufferScope OverlapCapsule(Vector3 point0, Vector3 point1, float radius, int layerMask,
            QueryTriggerInteraction trigger = QueryTriggerInteraction.Ignore)
        {
            var buf = RentColliders();
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(point0, point1, radius, buf, layerMask, trigger)) == buf.Length)
                Array.Resize(ref buf, buf.Length * 2);
            return new ColliderBufferScope(buf, count);
        }

        public static HitBufferScope RaycastSorted(Vector3 origin, Vector3 direction, float maxDistance, int layerMask,
            QueryTriggerInteraction trigger = QueryTriggerInteraction.Ignore)
        {
            var buf = RentHits();
            int count;
            while ((count = Physics.RaycastNonAlloc(origin, direction, buf, maxDistance, layerMask, trigger)) == buf.Length)
                Array.Resize(ref buf, buf.Length * 2);
            InsertionSortByDistance(buf, count);
            return new HitBufferScope(buf, count);
        }

        public static HitBufferScope SphereCastSorted(Vector3 origin, float radius, Vector3 direction, float maxDistance,
            int layerMask, QueryTriggerInteraction trigger = QueryTriggerInteraction.Ignore)
        {
            var buf = RentHits();
            int count;
            while ((count = Physics.SphereCastNonAlloc(origin, radius, direction, buf, maxDistance, layerMask, trigger)) == buf.Length)
                Array.Resize(ref buf, buf.Length * 2);
            InsertionSortByDistance(buf, count);
            return new HitBufferScope(buf, count);
        }

        public static bool HasLineOfSight(Vector3 from, Vector3 to, int occluderMask) =>
            !Physics.Linecast(from, to, occluderMask, QueryTriggerInteraction.Ignore);

        public static Vector3 ProjectToGround(Collider ground, Vector3 at, float upOffset = 3f, float maxDistance = 12f) =>
            ground && ground.Raycast(new Ray(at + Vector3.up * upOffset, Vector3.down), out var hit, maxDistance)
                ? hit.point : at;

        static void InsertionSortByDistance(RaycastHit[] hits, int count)
        {
            for (int i = 1; i < count; i++)
            {
                var key = hits[i];
                float dist = key.distance;
                int j = i - 1;
                while (j >= 0 && hits[j].distance > dist)
                {
                    hits[j + 1] = hits[j];
                    j--;
                }
                hits[j + 1] = key;
            }
        }
    }
}
