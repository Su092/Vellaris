using System.Collections.Generic;
using UnityEngine;

namespace S.Battle
{
    // Find a point on the visible animated body only when a magnetic hit occurs.
    internal sealed class MagneticContactSampler
    {
        internal readonly struct Contact
        {
            public readonly Transform Bone;
            readonly Vector3 local;
            public Contact(Transform bone,Vector3 point)
            {
                Bone=bone;
                local=bone.InverseTransformPoint(point);
            }
            public Vector3 Position => Bone.TransformPoint(local);
        }

        sealed class Skin
        {
            public readonly Matrix4x4[] bind, pose;
            public readonly Vector3[] vertices;
            public readonly BoneWeight[] weights;

            public Skin(Mesh mesh)
            {
                bind=mesh.bindposes;
                pose=new Matrix4x4[bind.Length];
                var source=mesh.vertices;
                var influences=mesh.boneWeights;
                // Bound per-hit work on the high-resolution enemy meshes.
                int count=Mathf.Min(source.Length,512);
                vertices=new Vector3[count];
                weights=new BoneWeight[count];
                for (int i=0;i<count;i++)
                {
                    int index=i*(source.Length-1)/Mathf.Max(1,count-1);
                    vertices[i]=source[index];
                    weights[i]=influences[index];
                }
            }

            public Contact Find(Transform[] bones,Vector3 axis,Vector3 near,float width)
            {
                for (int i=0;i<bind.Length;i++) pose[i]=bones[i].localToWorldMatrix*bind[i];
                float best=float.NegativeInfinity;
                int selected=0;
                Vector3 point=near;
                for (int i=0;i<vertices.Length;i++)
                {
                    var w=weights[i];
                    Vector3 v=vertices[i];
                    Vector3 world=pose[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0;
                    if (w.weight1>0) world+=pose[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1;
                    if (w.weight2>0) world+=pose[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2;
                    if (w.weight3>0) world+=pose[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;
                    var delta=world-near;
                    float depth=Vector3.Dot(delta,axis);
                    float score=depth-.36f*(delta-axis*depth).sqrMagnitude/width;
                    if (score<=best) continue;
                    best=score;
                    selected=i;
                    point=world;
                }
                return new Contact(bones[weights[selected].boneIndex0],point);
            }
        }

        readonly Dictionary<Mesh,Skin> skins=new Dictionary<Mesh,Skin>();
        public Contact Sample(BattleEnemy enemy,Vector3 axis,Vector3 near)
        {
            if (enemy.PracticeTarget)
                return new Contact(enemy.transform, enemy.GetComponent<BoxCollider>().ClosestPoint(near + axis));
            var body=enemy.BodyRenderer;
            var mesh=body.sharedMesh;
            if (!mesh.isReadable || mesh.bindposeCount==0)
                return new Contact(enemy.transform,body.bounds.ClosestPoint(near+axis*body.bounds.size.magnitude));
            if (!skins.TryGetValue(mesh,out var skin)) skins[mesh]=skin=new Skin(mesh);
            return skin.Find(body.bones,axis,near,Mathf.Max(.1f,body.bounds.extents.magnitude));
        }
    }
}
