using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace S.EditorTools
{
    public static class OutdoorLandscapeBuilder
    {
        const string Res = "Assets/_Game/Res/";
        const string Terrain = Res + "Model/Arena/Shared/Arena_Mesh_Ground.asset";
        const string Materials = Res + "Material/Arena/Shared/Arena_Material_";
        const string Scenes = Res + "Scene/Arena/Arena_Scene_";
        const string Preview = "workspace/refs/Landscape/";
        const int Segments = 120;
        const float Spacing = 2.5f;

        // A level central play space opens onto low banks and distant rolling ground.
        static float Height(float x, float z)
        {
            float bend = 4.8f*Mathf.Sin(z*.095f+.8f) + 4.2f*Mathf.Sin(z*.049f-1.3f);
            float bank = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(4, 22, Mathf.Abs(x-bend)));
            float waves = .75f*Mathf.Sin(x*.15f + z*.07f) + .46f*Mathf.Cos(z*.22f-x*.07f);
            float distance = Mathf.Sqrt(x*x+z*z);
            float outer = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(25, 78, distance));
            return .17f*waves + bank*(1.3f + waves) +
                   outer*(2.1f + 1.85f*Mathf.Sin(z*.095f+x*.055f) + 1.05f*Mathf.Cos(x*.105f));
        }

        static Mesh BakeGround()
        {
            int stride = Segments + 1;
            var vertices = new Vector3[stride*stride];
            var uv = new Vector2[vertices.Length];
            var indices = new int[Segments*Segments*6];
            for (int z=0; z<stride; z++)
            for (int x=0; x<stride; x++)
            {
                int i = z*stride+x;
                float px = (x-Segments*.5f)*Spacing;
                float pz = (z-Segments*.5f)*Spacing;
                vertices[i] = new Vector3(px,Height(px,pz),pz);
                uv[i] = new Vector2(x/(float)Segments,z/(float)Segments);
                if (x==Segments || z==Segments) continue;
                int t = (z*Segments+x)*6;
                indices[t]=i; indices[t+1]=i+stride; indices[t+2]=i+1;
                indices[t+3]=i+1; indices[t+4]=i+stride; indices[t+5]=i+stride+1;
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Terrain);
            if (!mesh)
            {
                mesh = new Mesh { name = "Arena_Mesh_Ground" };
                AssetDatabase.CreateAsset(mesh,Terrain);
            }
            mesh.Clear();
            mesh.vertices=vertices; mesh.uv=uv; mesh.triangles=indices;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material Palette(string surface, string period, bool night)
        {
            var shader = Shader.Find("S/Outdoor/Procedural " + surface);
            if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Cannot render " + surface);
            string path = Materials + surface + period + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.shader=shader; mat.SetFloat("_Night",night ? 1 : 0);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public const string GrovePath = Res + "Model/Prefabs/Arena_Prefab_ObstacleGrove.prefab";

        static readonly string[] TreeNames = {
            "BowerTree", "BudTree", "WindCombTree", "LanternTree", "CloudForkTree", "TerraceTree"
        };
        static readonly string[] StoneNames = {
            "SplitStone", "SlabStone", "CairnStone", "WhalebackStone", "LeaningStone", "PebbleShoal"
        };
        static readonly string[] PillarNames = {
            "FlaredMonolith", "LeaningPylon", "ArchGate", "BasaltHexPillar", "ChiselPillar", "RiftPillar", "ButtressPillar"
        };

        static GameObject BakeGrove(Material obstacleMaterial)
        {
            Directory.CreateDirectory(Res+"Model/Prefabs");
            AssetDatabase.Refresh();
            var models = new System.Collections.Generic.Dictionary<string, GameObject>();
            foreach (var family in new[] { TreeNames, StoneNames, PillarNames })
            foreach (var name in family)
            {
                string path = Res + "Model/Arena/Map01/Arena_Model_" + name + ".fbx";
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset) throw new FileNotFoundException(path);
                models.Add(name, asset);
            }

            var root = new GameObject("Arena_Prefab_ObstacleGrove");
            var centres = new System.Collections.Generic.List<Vector2>();
            void Place(string name, float x, float z, float scale, float yaw)
            {
                var obj = (GameObject)PrefabUtility.InstantiatePrefab(models[name],root.transform);
                bool pillar = Array.IndexOf(PillarNames, name) >= 0;
                float baseInset = pillar ? .55f : .035f;
                obj.transform.localPosition = new Vector3(x, Height(x,z)-baseInset, z);
                obj.transform.localRotation = Quaternion.Euler(0,yaw,0);
                obj.transform.localScale = Vector3.one*scale;
                foreach (var renderer in obj.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterial = obstacleMaterial;
                if (Array.IndexOf(TreeNames, name) >= 0)
                {
                    var trunk = obj.AddComponent<CapsuleCollider>();
                    trunk.radius = name == "BudTree" ? .26f : .33f;
                    trunk.height = 3.0f;
                    trunk.center = Vector3.up*(trunk.height*.5f);
                }
                else
                {
                    foreach (var filter in obj.GetComponentsInChildren<MeshFilter>())
                        filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                }
                centres.Add(new Vector2(x,z));
            }

            try
            {
                // Frame the starting view; openings between groups are wide enough to walk through.
                Place("BowerTree",-4.4f,-6.6f,1.16f,18);
                Place("SlabStone",-3.0f,-5.9f,.72f,41);
                Place("SplitStone",5.7f,-8.8f,.94f,122);
                Place("LanternTree",9.6f,-2.4f,1.02f,8);
                Place("WindCombTree",-11,8,1.28f,52);
                Place("CairnStone",-6.7f,4,.85f,78);
                Place("CloudForkTree",8.3f,10,.97f,-17);
                Place("PebbleShoal",11.4f,11.6f,.9f,24);
                Place("BudTree",16,16,1.15f,45);
                Place("TerraceTree",-3.5f,21,1.12f,156);
                Place("WhalebackStone",13,24,.90f,128);
                Place("LeaningStone",-15,-5,1.05f,21);

                // The arch crosses the open approach. Side landmarks frame it at player height.
                Place("ArchGate",5,27,1.05f,3);
                Place("FlaredMonolith",-16,20,.94f,16);
                Place("ChiselPillar",23,27,.92f,-18);
                Place("RiftPillar",-32,48,1.12f,16);
                Place("BasaltHexPillar",33,-25,.98f,22);
                Place("ButtressPillar",-29,-23,1.0f,-15);
                Place("LeaningPylon",19,63,1.12f,-19);
                var rng = new System.Random(1841);
                float Range(float lo,float hi) => Mathf.Lerp(lo,hi,(float)rng.NextDouble());
                for (int i=0;i<190;i++)
                {
                    float x=Range(-140,140), z=Range(-140,140);
                    var point=new Vector2(x,z);
                    if ((point-new Vector2(1.5f,-17)).sqrMagnitude<24*24 ||
                        centres.Exists(p=>(p-point).sqrMagnitude<54)) continue;
                    bool tree = rng.Next(2) == 0;
                    var family = tree ? TreeNames : StoneNames;
                    Place(family[rng.Next(family.Length)],x,z,Range(.74f,1.55f),Range(0,360));
                    if (tree && i%3==0)
                        Place(StoneNames[rng.Next(StoneNames.Length)],x+2.4f,z+1.1f,Range(.52f,.86f),Range(0,360));
                }
                return PrefabUtility.SaveAsPrefabAsset(root,GrovePath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static GameObject PlaceGrove(GameObject prefab, Material nightMaterial = null)
        {
            var grove = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (nightMaterial)
                foreach (var renderer in grove.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.sharedMaterial = nightMaterial;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            return grove;
        }

        public static S.World.LandscapeGrassField AddGrass(GameObject ground)
        {
            const string modelPath = Res + "Model/Arena/Shared/Arena_Model_RoundGrass.fbx";
            const string materialPath = Materials + "Grass.mat";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("S/Outdoor/Grass Cards")) { enableInstancing = true };
                AssetDatabase.CreateAsset(material,materialPath);
            }
            if (!ground.TryGetComponent<S.World.LandscapeGrassField>(out var field))
                field = ground.AddComponent<S.World.LandscapeGrassField>();
            field.Configure(model.GetComponentInChildren<MeshFilter>().sharedMesh,material);
            return field;
        }

        public static S.World.LandscapeShadowLight AddSun(MeshRenderer ground, Transform grove)
        {
            var light = new GameObject("Arena Sun", typeof(Light)).GetComponent<Light>();
            light.type = LightType.Directional;
            RenderSettings.sun = light;
            var shadows = light.gameObject.AddComponent<S.World.LandscapeShadowLight>();
            shadows.Configure(ground, grove, Shader.Find("Hidden/S/Outdoor/ShadowStamp"));
            return shadows;
        }

        static void Capture(Camera camera, string path)
        {
            const int w=1600, h=900;
            var target = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB, 2);
            var previous = RenderTexture.active;
            var oldTarget = camera.targetTexture;
            var image = new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target; camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,w,h),0,0);
                image.Apply();
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=oldTarget; RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        [MenuItem("S/Environment/Bake Ground and Sky Previews")]
        public static void Bake()
        {
            foreach (string root in new[]{"Model","Material","Scene"})
                Directory.CreateDirectory(Res+root+"/Arena");
            Directory.CreateDirectory(Preview);
            AssetDatabase.Refresh();
            var mesh = BakeGround();
            var grove = BakeGrove(Palette("Obstacle","Day",false));
            var previous = SceneManager.GetActiveScene();
            foreach (bool night in new[]{false,true})
            {
                string period = night ? "Night" : "Day";
                string path = Scenes+period+".unity";
                if (SceneManager.GetSceneByPath(path).isLoaded)
                    throw new InvalidOperationException("Close the generated scene before rebaking: "+path);
                var mode = Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,mode);
                SceneManager.SetActiveScene(scene);
                try
                {
                    RenderSettings.skybox=Palette("Sky",period,night);
                    RenderSettings.fog=false;
                    var ground=new GameObject("Ground",typeof(MeshFilter),typeof(MeshRenderer));
                    ground.GetComponent<MeshFilter>().sharedMesh=mesh;
                    ground.GetComponent<MeshRenderer>().sharedMaterial=Palette("Ground",period,night);
                    var obstacles = PlaceGrove(grove,night ? Palette("Obstacle","Night",true) : null);
                    AddSun(ground.GetComponent<MeshRenderer>(),obstacles.transform);
                    AddGrass(ground);
                    var camera=new GameObject("Landscape Camera",typeof(Camera)).GetComponent<Camera>();
                    camera.tag="MainCamera"; camera.clearFlags=CameraClearFlags.Skybox;
                    camera.fieldOfView=65; camera.farClipPlane=450; camera.nearClipPlane=.1f;
                    camera.allowHDR=false;
                    camera.transform.SetPositionAndRotation(new Vector3(1.5f,3.35f,-17f),Quaternion.Euler(5,7,0));
                    if (!EditorSceneManager.SaveScene(scene,path)) throw new IOException(path);
                    Capture(camera,Preview+"Arena_Render_"+period+".png");
                }
                finally
                {
                    if (previous.isLoaded)
                    {
                        SceneManager.SetActiveScene(previous);
                        EditorSceneManager.CloseScene(scene,true);
                    }
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Outdoor ground and sky baked and rendered.");
        }
    }
}

