using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using S.World;

namespace S.EditorTools
{
    // Bake parallel sun rays against render triangles, including non-colliding meshes.
    // Light space is XZ + Y * slope, the same convention as LandscapeShadowLight.
    public static class Map08SunBake
    {
        const string Root = "Assets/_Game/Res/";
        public const string FileName = Root+"Texture/Arena/Arena_Texture_Map08Sun.png";
        const int Size = 2048, Samples = 2, N = Size*Samples, Strip = 64;
        const float Span = 224f;
        enum Surface : byte { Ground, Solid, Cap }
        struct Face
        {
            public Vector3 a, b, c;
            public Surface type;
            public float extinction, surfaceLoss;
        }
        struct Ray
        {
            public float floor, depth, loss;
            public short winding, faces;
            public bool opaque;
        }

        static Vector3 Project(Vector3 p,Vector2 slope)
        {
            return new Vector3((p.x+p.y*slope.x)*(N/Span)+N*.5f-.5f,
                (p.z+p.y*slope.y)*(N/Span)+N*.5f-.5f,p.y);
        }

        // At each fixed light coordinate compute the ray/triangle intersection
        // height with barycentric coordinates. Subtract exit heights from entry
        // heights to integrate length through all shells, including stacked caps.
        static void Trace(Face f,int start,Ray[] rays)
        {
            var a=f.a;var b=f.b;var c=f.c;
            float det=(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
            if(Math.Abs(det)<1e-7f)return;
            int low=Math.Max(0,(int)Math.Ceiling(Math.Min(a.x,Math.Min(b.x,c.x))));
            int high=Math.Min(N-1,(int)Math.Floor(Math.Max(a.x,Math.Max(b.x,c.x))));
            int bottom=Math.Max(start,(int)Math.Ceiling(Math.Min(a.y,Math.Min(b.y,c.y))));
            int top=Math.Min(start+Strip-1,(int)Math.Floor(Math.Max(a.y,Math.Max(b.y,c.y))));
            float ux=(c.y-a.y)/det,uy=(a.x-c.x)/det,vx=(a.y-b.y)/det,vy=(b.x-a.x)/det;
            for(int y=bottom;y<=top;y++)
            for(int x=low;x<=high;x++)
            {
                float u=(x-a.x)*ux+(y-a.y)*uy,v=(x-a.x)*vx+(y-a.y)*vy;
                if(u<0||v<0||u+v>1)continue;
                float h=a.z+(b.z-a.z)*u+(c.z-a.z)*v;
                ref Ray r=ref rays[(y-start)*N+x];
                if(f.type==Surface.Ground){r.floor=Math.Max(h,r.floor);continue;}
                if(r.opaque||h<=r.floor+.003f)continue;
                if(f.type==Surface.Solid){r.opaque=true;continue;}
                short sign=(short)(det<0?1:-1);
                r.winding+=sign;r.depth+=sign*h*f.extinction;r.faces++;r.loss+=f.surfaceLoss;
            }
        }

        static float Transmit(float length)
        {
            // Stylized transmission band, using optical path length in cap tissue.
            float t=Mathf.Clamp01((2.27f-length)/.48f);
            return .78f*t*t*(3f-2f*t);
        }

        static byte[] Bake(MeshRenderer ground,Transform obstacles,Vector2 slope)
        {
            var strips=Enumerable.Range(0,N/Strip).Select(i=>new List<Face>()).ToArray();
            int meshes=0,triangles=0;
            void Add(MeshRenderer renderer,bool terrain)
            {
                if(!renderer.enabled||!renderer.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)return;
                var mesh=filter.sharedMesh;
                var pos=mesh.vertices;var tris=mesh.triangles;
                var mat=renderer.localToWorldMatrix;
                bool giant=!terrain&&renderer.transform.IsChildOf(obstacles.GetChild(0));
                var uv=giant?mesh.uv:null;
                bool heart=renderer.name=="Arena_Model_CCHeartcap";
                for(int j=0;j<pos.Length;j++)pos[j]=Project(mat.MultiplyPoint3x4(pos[j]),slope);
                for(int j=0;j<tris.Length;j+=3)
                {
                    int i=tris[j];
                    var a=pos[i];var b=pos[tris[j+1]];var c=pos[tris[j+2]];
                    if(Math.Min(a.x,Math.Min(b.x,c.x))>N-1||Math.Max(a.x,Math.Max(b.x,c.x))<0)continue;
                    int lo=Math.Max(0,(int)Math.Floor(Math.Min(a.y,Math.Min(b.y,c.y))/Strip));
                    int hi=Math.Min(strips.Length-1,(int)Math.Floor(Math.Max(a.y,Math.Max(b.y,c.y))/Strip));
                    // Only cap skin and gills on giant models transmit. Stems,
                    // rocks, rim walls, pendants and the three arches occlude.
                    int row=giant?Mathf.FloorToInt(uv[i].y*8):-1;
                    bool cap=giant&&(row==1||row==2||row==4)&&Math.Min(a.z,Math.Min(b.z,c.z))>5f;
                    // The softer heartcap has a lower absorption per metre of tissue.
                    float extinction=heart ? .408f : 1f;
                    var face=new Face{a=a,b=b,c=c,extinction=extinction,type=terrain?Surface.Ground:cap?Surface.Cap:Surface.Solid};
                    if(cap)
                    {
                        // Grazing rays through pleated gills lose more light at each interface.
                        Vector3 ab=b-a,ac=c-a;
                        Vector3 ToWorld(Vector3 d)=>new Vector3(d.x*(Span/N)-slope.x*d.z,d.z,d.y*(Span/N)-slope.y*d.z);
                        Vector3 normal=Vector3.Cross(ToWorld(ab),ToWorld(ac)).normalized;
                        float cosine=Mathf.Abs(Vector3.Dot(normal,new Vector3(slope.x,-1,slope.y).normalized));
                        face.surfaceLoss=.56f*(1-cosine)*(1-cosine);
                    }
                    for(int k=lo;k<=hi;k++)strips[k].Add(face);
                }
                meshes++;triangles+=tris.Length/3;
            }
            Add(ground,true);
            foreach(var r in obstacles.GetComponentsInChildren<MeshRenderer>())Add(r,false);
            Debug.Log($"SUN meshes {meshes} triangles {triangles} slope {slope.x:F6} {slope.y:F6} rays {N*N}");
            float obliquity=Mathf.Sqrt(1+slope.sqrMagnitude);
            var result=new byte[Size*Size];
            var histogram=new long[46];
            var direct=new byte[result.Length];
            Parallel.For(0,strips.Length,new ParallelOptions{MaxDegreeOfParallelism=8},k=>{
                int start=k*Strip;
                var rays=new Ray[Strip*N];
                for(int i=0;i<rays.Length;i++)rays[i].floor=-500;
                foreach(var f in strips[k])Trace(f,start,rays);
                var bins=new long[histogram.Length];
                for(int j=0;j<Strip;j+=Samples)
                for(int x=0;x<N;x+=Samples)
                {
                    float light=0,open=0;
                    for(int dy=0;dy<Samples;dy++)
                    for(int dx=0;dx<Samples;dx++)
                    {
                        Ray r=rays[(j+dy)*N+x+dx];
                        float tx=x+dx+.5f-N*.5f,tz=j+start+dy+.5f-N*.5f;
                        int bucket;
                        if(r.opaque||r.floor < -400)bucket=0;
                        else if(r.faces==0){light+=1;open+=1;bucket=1;}
                        else if(r.winding!=0||r.depth<0)bucket=2;
                        else{
                            float path=r.depth*obliquity+r.loss;
                            light+=Transmit(path);
                            bucket=Math.Min(bins.Length-1,3+(int)(path*4));
                        }
                        if(tx*tx+tz*tz<85f*85f*N*N/(Span*Span))bins[bucket]++;
                    }
                    int p=((start+j)/Samples)*Size+x/Samples;
                    result[p]=(byte)(light*255/(Samples*Samples)+.5f);
                    direct[p]=(byte)(open*255/(Samples*Samples)+.5f);
                }
                lock(histogram)for(int i=0;i<bins.Length;i++)histogram[i]+=bins[i];
            });
            Debug.Log("SUN opaque, clear, incomplete, then .25m optical depth bins: "+string.Join(",",histogram));
            if(Application.isBatchMode&&Directory.Exists("SunProof")) {
                Save("SunProof/Direct.png",direct);
                Save("SunProof/Sun.png",result);
            }
            return result;
        }

        static void Save(string file,byte[] light)
        {
            var tex=new Texture2D(Size,Size,TextureFormat.RGB24,false,true);
            var rgb=new byte[light.Length*3];
            for(int i=0;i<light.Length;i++)rgb[i*3]=rgb[i*3+1]=rgb[i*3+2]=light[i];
            tex.LoadRawTextureData(rgb);tex.Apply(false);
            File.WriteAllBytes(file,tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        [MenuItem("Tools/Arena/Map08/Bake canopy sunlight")]
        public static void Run()
        {
            var scene=SceneManager.GetActiveScene();
            if(scene.name!="Arena_Scene_Map08")throw new InvalidOperationException("Open Map08 to bake canopy lighting.");
            var g=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<LandscapeDayNight>()).Single();
            var sun=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<LandscapeShadowLight>()).Single();
            var dir=sun.transform.forward;
            if(dir.y>=-.01f)throw new InvalidOperationException("Sun must point down");
            var slope=new Vector2(dir.x,dir.z)/-dir.y;
            Save(FileName,Bake(g.GetComponent<MeshRenderer>(),g.ObstacleGroup,slope));
            AssetDatabase.ImportAsset(FileName,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(FileName);
            importer.textureType=TextureImporterType.Default;
            importer.alphaSource=TextureImporterAlphaSource.None;
            importer.sRGBTexture=false;importer.mipmapEnabled=true;importer.isReadable=false;
            importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;
            importer.anisoLevel=4;importer.textureCompression=TextureImporterCompression.Uncompressed;
            var settings=importer.GetDefaultPlatformTextureSettings();
            settings.maxTextureSize=Size;settings.format=TextureImporterFormat.R8;
            importer.SetPlatformTextureSettings(settings);importer.SaveAndReimport();
            var map=AssetDatabase.LoadAssetAtPath<Texture2D>(FileName);
            Debug.Log($"SUN baked {map.width}x{map.height} {map.format} mip levels {map.mipmapCount}");
            foreach(string name in new[]{"GroundDay","GroundNight","Grass"}){
                var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"Material/Arena/Arena_Material_Map08"+name+".mat");
                if(!m.HasProperty("_Map08Sun"))continue;
                m.SetTexture("_Map08Sun",map);
                m.SetVector("_Map08SunProjection",new Vector4(slope.x,slope.y,1/Span,1/Span));
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssetIfDirty(m);
            }
        }
    }
}