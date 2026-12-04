using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using GuardianesDelUmbral;

// Authoring tool only. The scene contains ordinary editable objects, not a runtime generator.
public static class GuardianSceneBuilder
{
    public const string Root = "Assets/GuardianesDelUmbral";
    public const string ScenePath = Root + "/Scenes/GuardianesDelUmbral.unity";
    const string Kit = "Assets/ScansFactory/RuinedCrypt/";
    static readonly Color Cyan = new Color(.18f,.85f,1f);
    static readonly Color Amber = new Color(1f,.52f,.12f);
    static Material earth, stone, darkStone, cyan, gold, muted;
    static Transform garden, crypt, sanctuary, forest, gameplay;
    static List<GuardianInteractable> nodes;
    static List<GuardianGuidePoint> route;
    static int decorCount;

    [MenuItem("Guardianes/Abrir nivel")]
    public static void Open()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
    }

    [MenuItem("Guardianes/Crear nivel por primera vez")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Salir de Play antes de crear el nivel.");
        if (File.Exists(ScenePath)) throw new InvalidOperationException("La escena ya existe. Abrila desde Guardianes/Abrir nivel; no se sobrescribe tu trabajo.");
        foreach (var folder in new[]{Root, Root+"/Scenes",Root+"/Materials",Root+"/Meshes",Root+"/Settings"}) Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
        Directory.CreateDirectory("CodexBackups");
        // Preserve any unsaved scene without overwriting the user's existing asset.
        for (int i=0;i<SceneManager.sceneCount;i++)
        {
            var old = SceneManager.GetSceneAt(i);
            if (old.isDirty && old.isLoaded && !EditorSceneManager.SaveScene(old, "CodexBackups/AntesGuardianes_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+i+".unity", true))
                throw new IOException("No se pudo respaldar la escena abierta. Se conserva abierta sin reemplazarla.");
        }
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "GuardianesDelUmbral";
        nodes = new List<GuardianInteractable>(); route = new List<GuardianGuidePoint>(); decorCount=0;
        UnityEngine.Random.InitState(71124);
        earth = Surface("Tierra y musgo", "TerrainData/t_Landscape_01_01_bc.png", "TerrainData/t_Landscape_01_01_n.png",new Color(.65f,.69f,.62f));
        stone = Surface("Piedra del camino", "Textures/t_TileGround_01_01_bc.png", "Textures/t_TileGround_01_01_n.png",new Color(.66f,.68f,.65f));
        darkStone = Surface("Piedra de contencion", "Textures/t_TileGround_01_01_bc.png", "Textures/t_TileGround_01_01_n.png",new Color(.32f,.36f,.35f));
        cyan=Glow("Luz del vinculo",Cyan,1400); gold=Glow("Brasa antigua",Amber,900); muted=Glow("Sello dormido",new Color(.22f,.37f,.4f),100);
        garden=Group("01 · JARDÍN DE LAS BRASAS — exterior");
        crypt=Group("02 · CRIPTA DE LOS ECOS — interior");
        sanctuary=Group("03 · SANTUARIO DEL ALBA — exterior");
        forest=Group("04 · BOSQUE Y LÍMITES");
        gameplay=Group("05 · JUGABILIDAD Y GUÍA");
        Environment(); Terrain(); Exterior(); Interior(); FinalCourtyard(); Boundaries();
        Gameplay();
        PolishScene();
        // No source audio is instantiated: all sound authoring is reserved for Wwise.
        foreach(var source in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include,FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(source);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene,ScenePath);
        var builds = EditorBuildSettings.scenes.Where(s=>s.path!=ScenePath).ToList();
        builds.Insert(0,new EditorBuildSettingsScene(ScenePath,true)); EditorBuildSettings.scenes=builds.ToArray();
        Selection.activeGameObject = GameObject.Find("Jugador");
        if(SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.LookAt(new Vector3(0,1.5f,18),Quaternion.Euler(49,-28,0),65);
        Audit();
        File.WriteAllText("CodexBackups/GuardianBuild-success.txt","Created "+ScenePath+"\nArt instances: "+decorCount+"\n"+DateTime.Now);
        Debug.Log("GUARDIANES: escena creada y guardada: "+ScenePath);
    }

    static Transform Group(string name, Transform parent=null)
    { var o=new GameObject(name); if(parent)o.transform.SetParent(parent,false); return o.transform; }
    static Material Surface(string name,string albedo,string normal,Color color)
    {
        var m=new Material(Shader.Find("HDRP/Lit")){name=name};
        m.SetColor("_BaseColor",color); m.SetTexture("_BaseColorMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Kit+albedo));
        m.SetTexture("_NormalMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Kit+normal));
        m.SetFloat("_NormalScale",.75f);m.SetFloat("_Smoothness",.24f);m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        HDMaterial.ValidateMaterial(m); AssetDatabase.CreateAsset(m,Root+"/Materials/"+name+".mat"); return m;
    }
    static Material Glow(string name,Color color,float luminance)
    {
        var m=new Material(Shader.Find("HDRP/Unlit")){name=name};m.SetColor("_UnlitColor",color);
        m.SetColor("_EmissiveColor",color*luminance); HDMaterial.ValidateMaterial(m);
        AssetDatabase.CreateAsset(m,Root+"/Materials/"+name+".mat"); return m;
    }
    static GameObject Block(string name,Vector3 center,Vector3 size,Material material,Transform parent,bool collider=true)
    {
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.SetParent(parent);o.transform.position=center;o.transform.localScale=size;
        o.GetComponent<Renderer>().sharedMaterial=material;
        if(material==stone||material==darkStone)
        {
            var mesh=UnityEngine.Object.Instantiate(o.GetComponent<MeshFilter>().sharedMesh);mesh.name=name;
            var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
            for(int i=0;i<vertices.Length;i++)
            {
                var p=Vector3.Scale(vertices[i],size)+center;var n=normals[i];
                uv[i]=Mathf.Abs(n.y)>.5f?new Vector2(p.x,p.z)/2:Mathf.Abs(n.x)>.5f?new Vector2(p.z,p.y)/2:new Vector2(p.x,p.y)/2;
            }
            mesh.uv=uv;AssetDatabase.CreateAsset(mesh,Root+"/Meshes/Mamposteria_"+Guid.NewGuid().ToString("N").Substring(0,8)+".asset");o.GetComponent<MeshFilter>().sharedMesh=mesh;
        }
        if(!collider)UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());
        return o;
    }
    static GameObject Art(string name,Vector3 foot,Transform parent,float scale=1,float yaw=0,Vector3? fit=null,bool collider=true)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Kit+"Prefabs/"+name+".prefab");
        if(!asset)throw new Exception("Missing prefab "+name);
        var o=(GameObject)PrefabUtility.InstantiatePrefab(asset);o.transform.SetParent(parent);o.transform.rotation=Quaternion.Euler(0,yaw,0);o.transform.localScale=Vector3.one*scale;
        // Keep source prefab connections and materials. Local instance modifications only.
        var b=Bounds(o);
        if(fit.HasValue)
        {
            var s=fit.Value; o.transform.localScale=Vector3.Scale(o.transform.localScale,new Vector3(s.x/b.size.x,s.y/b.size.y,s.z/b.size.z));b=Bounds(o);
        }
        o.transform.position+=foot-new Vector3(b.center.x,b.min.y,b.center.z);
        foreach(var a in o.GetComponentsInChildren<AudioSource>(true))UnityEngine.Object.DestroyImmediate(a);
        foreach(var t in o.GetComponentsInChildren<Transform>(true))GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        if(!collider)foreach(var c in o.GetComponentsInChildren<Collider>(true))c.enabled=false;
        decorCount++;return o;
    }
    static Bounds Bounds(GameObject o)
    {
        var rs=o.GetComponentsInChildren<Renderer>(true);var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
    }
    static Light Lamp(string name,Vector3 pos,Color color,float intensity,float range,Transform parent,bool shadows=false,LightType type=LightType.Point)
    {
        var o=new GameObject(name);o.transform.SetParent(parent);o.transform.position=pos;
        var l=o.AddComponent<Light>();l.type=type;l.color=color;l.range=range;l.shadows=shadows?LightShadows.Soft:LightShadows.None;
        o.AddComponent<HDAdditionalLightData>();var unit=type==LightType.Directional?LightUnit.Lux:LightUnit.Lumen;
        l.intensity=LightUnitUtils.ConvertIntensity(l,intensity,unit,LightUnitUtils.GetNativeLightUnit(type));l.lightUnit=unit;return l;
    }
    static void Environment()
    {
        var root=Group("00 · ATMÓSFERA — HDRP, sin audio");
        var sun=Lamp("Luz rasante del atardecer",Vector3.zero,new Color(1,.79f,.52f),10000,100,root,true,LightType.Directional);
        sun.transform.rotation=Quaternion.Euler(26,-34,0);RenderSettings.sun=sun;
        var fill=Lamp("Relleno del cielo",Vector3.zero,new Color(.42f,.64f,1),750,100,root,false,LightType.Directional);fill.transform.rotation=Quaternion.Euler(62,155,0);
        var v=root.gameObject.AddComponent<Volume>();v.isGlobal=true;v.priority=10;
        var profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,Root+"/Settings/Atardecer del umbral.asset");v.sharedProfile=profile;
        var ve=profile.Add<VisualEnvironment>(true);ve.skyType.value=(int)SkyType.HDRI;ve.skyAmbientMode.value=SkyAmbientMode.Dynamic;
        var sky=profile.Add<HDRISky>(true);sky.hdriSky.value=AssetDatabase.LoadAssetAtPath<Cubemap>(Kit+"Demo/SkyAndFog/Sky_01/t_Sky_01_01_bc.hdr");sky.rotation.value=130;sky.exposure.value=1;
        var exposure=profile.Add<Exposure>(true);exposure.mode.value=ExposureMode.Automatic;exposure.limitMin.value=5;exposure.limitMax.value=11;exposure.compensation.value=.7f;exposure.adaptationSpeedDarkToLight.value=2;exposure.adaptationSpeedLightToDark.value=2;
        var fog=profile.Add<Fog>(true);fog.enabled.value=true;fog.enableVolumetricFog.value=true;fog.meanFreePath.value=125;fog.baseHeight.value=-2;fog.maximumHeight.value=24;fog.albedo.value=new Color(.48f,.59f,.62f);fog.anisotropy.value=.35f;
        var bloom=profile.Add<Bloom>(true);bloom.intensity.value=.18f;bloom.threshold.value=1;bloom.scatter.value=.65f;
        var tone=profile.Add<Tonemapping>(true);tone.mode.value=TonemappingMode.ACES;
        var ao=profile.Add<ScreenSpaceAmbientOcclusion>(true);ao.intensity.value=.9f;ao.radius.value=.7f;
        var vignette=profile.Add<Vignette>(true);vignette.intensity.value=.16f;vignette.smoothness.value=.6f;
        foreach(var c in profile.components)AssetDatabase.AddObjectToAsset(c,profile);
    }
    static void Terrain()
    {
        const int nx=65,nz=100;var vertices=new Vector3[(nx+1)*(nz+1)];var uv=new Vector2[vertices.Length];var tri=new List<int>();
        for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
        {
            float px=-65+x*2,pz=-55+z*2;float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(17,40,Mathf.Abs(px)));
            float y=-.025f+edge*(1.2f+Mathf.PerlinNoise(px*.045f+4,pz*.045f+8)*7);
            int i=z*(nx+1)+x;vertices[i]=new Vector3(px,y,pz);uv[i]=new Vector2(px/2.5f,pz/2.5f);
            if(x<nx&&z<nz){int j=i+nx+1;tri.AddRange(new[]{i,j,i+1,i+1,j,j+1});}
        }
        var mesh=new Mesh{name="Suelo de musgo y laderas"};mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=tri.ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,Root+"/Meshes/Bosque.asset");var o=new GameObject("Terreno continuo");o.transform.SetParent(forest);o.AddComponent<MeshFilter>().sharedMesh=mesh;o.AddComponent<MeshRenderer>().sharedMaterial=earth;o.AddComponent<MeshCollider>().sharedMesh=mesh;
        // Main route: gentle bends create changing sightlines before the sanctuary reveal.
        Path(new[]{new Vector3(2,0,-37),new Vector3(4,0,-29),new Vector3(0,0,-20),new Vector3(0,0,-6),new Vector3(0,0,12)},3.3f,garden);
        Path(new[]{new Vector3(0,0,-20),new Vector3(-10,0,-16),new Vector3(0,0,-12),new Vector3(10,0,-10),new Vector3(0,0,-5),new Vector3(-8,0,-1),new Vector3(0,0,4)},2.2f,garden);
        Block("Solado de la cripta",new Vector3(0,-.12f,29),new Vector3(15,.3f,34),stone,crypt);
        Path(new[]{new Vector3(0,0,46),new Vector3(0,0,55)},4,sanctuary);
    }
    static void Path(Vector3[] points,float width,Transform parent)
    {
        for(int i=0;i<points.Length-1;i++)
        {
            var a=points[i];var b=points[i+1];var dir=(b-a).normalized;var side=Vector3.Cross(Vector3.up,dir)*width/2;
            var verts=new[]{a-side,a+side,b-side,b+side};for(int j=0;j<4;j++)verts[j].y=.015f;
            var m=new Mesh{name="Tramo de sendero"};m.vertices=verts;m.uv=verts.Select(p=>new Vector2(p.x/2,p.z/2)).ToArray();m.triangles=new[]{0,2,1,1,2,3};m.RecalculateNormals();
            string meshPath=Root+"/Meshes/Camino_"+parent.name.Substring(0,2)+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+".asset";AssetDatabase.CreateAsset(m,meshPath);
            var o=new GameObject("Sendero de losas");o.transform.SetParent(parent);o.AddComponent<MeshFilter>().sharedMesh=m;o.AddComponent<MeshRenderer>().sharedMaterial=stone;
        }
    }
    static void Exterior()
    {
        for(int side=-1;side<=1;side+=2)
        {
            for(int i=0;i<5;i++)Art("sm_ChapelWall_01_0"+(i%3+1),new Vector3(side*15.2f,0,-23+i*6.2f),garden,.8f,side<0?0:180);
            for(int i=0;i<4;i++)Art("sm_ChapelColumn_01_01",new Vector3(side*4.6f,0,-31+i*9),garden,.8f);
            Art("sm_Bench_01_01",new Vector3(side*11,0,-25),garden,1,side<0?90:-90);
            for(int i=0;i<4;i++)Art("sm_Grave_01_01",new Vector3(side*(11.5f+(i%2)*1.6f),0,-22+i*4),garden,.85f,180+side*12);
        }
        Art("sm_ChapelArch_01_01",new Vector3(2,3.2f,-34),garden,1,90);
        Art("sm_ChapelColumn_01_01",new Vector3(-1.5f,0,-34),garden,1);
        Art("sm_ChapelColumn_01_02",new Vector3(5.5f,0,-34),garden,1);
        Art("sm_FallenTree_01_01",new Vector3(-13,0,-30),garden,.75f,35);
        Art("sm_RootsGround_01_01",new Vector3(12,0,2),garden,.8f,35,null,false);
        for(int i=0;i<36;i++)
        {
            float side=i%2==0?-1:1;float x=side*UnityEngine.Random.Range(5.4f,14.2f);float z=UnityEngine.Random.Range(-32,7);
            if(NearNode(x,z))continue;
            Art(i%4==0?"sm_GroundStones_01_01":i%3==0?"sm_Fern_01_01":"sm_Bush_01_01",new Vector3(x,0,z),garden,UnityEngine.Random.Range(.55f,1f),UnityEngine.Random.Range(0,360),null,false);
        }
        for(int i=0;i<10;i++){float z=-31+i*4;Brazier(new Vector3((i%2==0?-1:1)*3.7f,0,z),garden);}
        Portal(new Vector3(0,0,12),garden,"Umbral de la cripta");
        // Small intimate memory alcoves, visually distinct from the main route.
        foreach(var p in new[]{new Vector3(-10,0,-16),new Vector3(10,0,-10),new Vector3(-8,0,-1)})
        {
            Art("sm_ChapelColumnBase_01_01",p+new Vector3(-1.5f,0,1.5f),garden,.6f);
            Art("sm_ChapelColumnBase_01_02",p+new Vector3(1.5f,0,1.5f),garden,.6f);
            Art("sm_Rubble_01_01",p+new Vector3(2,0,1),garden,.65f,35,null,false);
        }
    }
    static bool NearNode(float x,float z){return Vector2.Distance(new Vector2(x,z),new Vector2(-10,-16))<2.2f||Vector2.Distance(new Vector2(x,z),new Vector2(10,-10))<2.2f||Vector2.Distance(new Vector2(x,z),new Vector2(-8,-1))<2.2f;}
    static void Portal(Vector3 p,Transform parent,string name)
    {
        var root=Group(name,parent);Art("sm_ChapelArch_01_01",p+new Vector3(0,3.3f,0),root,1,90);
        for(int s=-1;s<=1;s+=2){Art("sm_ChapelColumn_01_01",p+new Vector3(s*3.5f,0,0),root,1);Brazier(p+new Vector3(s*4.8f,0,-1.6f),root);}
    }
    static void Interior()
    {
        for(int side=-1;side<=1;side+=2)
        {
            // Backing closes holes in the scanned ruins and prevents leaving the interior.
            Block("Mamposteria de contencion",new Vector3(side*7.8f,2.8f,29),new Vector3(.6f,5.6f,34),darkStone,crypt);
            for(int i=0;i<13;i++)Art("sm_CryptWall_01_01",new Vector3(side*7.35f,0,14+i*2.5f),crypt,1,side<0?0:180,new Vector3(.5f,5.4f,2.52f));
            for(int i=0;i<5;i++)
            {
                float z=16+i*6;Art("sm_CryptColumn_01_01",new Vector3(side*5.4f,0,z),crypt,1,0,new Vector3(.85f,4.3f,.85f));
                Art("sm_Relief_01_01",new Vector3(side*7.05f,1.6f,z+2),crypt,1,side<0?0:180,null,false);
                Brazier(new Vector3(side*6.4f,0,z+1),crypt);
            }
        }
        for(int iz=0;iz<13;iz++)for(int ix=0;ix<5;ix++)
            Art("sm_CryptCeiling_02_01",new Vector3(-6+ix*3,5.35f,14+iz*2.5f),crypt,1,0);
        for(int i=0;i<5;i++)Art("sm_CryptArch_01_03",new Vector3(0,4,16+i*6),crypt,1,0,new Vector3(10.8f,1.4f,.8f));
        for(int i=0;i<9;i++)
        {
            float s=i%2==0?-1:1;Art(i%3==0?"sm_HumanRemains_01_01":"sm_Debris_01_01",new Vector3(s*6.5f,0,15+i*3.3f),crypt,.55f,i*31,null,false);
        }
        Portal(new Vector3(0,0,46),crypt,"Salida al santuario");
        Lamp("Rebote tenue de la cripta",new Vector3(0,4.5f,29),new Color(.3f,.48f,.6f),4200,24,crypt);
    }
    static void FinalCourtyard()
    {
        for(int i=0;i<6;i++)Block("Peldaño "+(i+1),new Vector3(0,.1f+i*.2f,54+i*.6f),new Vector3(8,.2f,.64f),stone,sanctuary);
        Block("Plataforma del santuario",new Vector3(0,.5f,69.8f),new Vector3(25,1.4f,25),darkStone,sanctuary);
        for(int s=-1;s<=1;s+=2)
        {
            for(int i=0;i<4;i++)Art("sm_ChapelWall_01_0"+(i%3+1),new Vector3(s*10.4f,1.2f,60+i*5.5f),sanctuary,1.1f,s<0?0:180);
            for(int i=0;i<3;i++)Art("sm_ChapelColumn_01_0"+(i+1),new Vector3(s*5.8f,1.2f,61+i*7),sanctuary,1.2f);
            for(int i=0;i<4;i++)Brazier(new Vector3(s*4,1.2f,59+i*6),sanctuary);
            Art("sm_Bench_01_01",new Vector3(s*8,1.2f,66),sanctuary,1,s<0?90:-90);
            Art("sm_Roots_01_01",new Vector3(s*11,1.2f,73),sanctuary,.8f,s*20,null,false);
        }
        Art("sm_ChapelArch_01_01",new Vector3(0,5,75),sanctuary,1.55f,90);
        for(int s=-1;s<=1;s+=2)Art("sm_ChapelColumn_02_01",new Vector3(s*5.4f,1.2f,75),sanctuary,1,0,new Vector3(1.1f,5.2f,1.1f));
        for(int i=0;i<18;i++)
        {
            float a=i*Mathf.PI*2/18;Art("sm_GroundStones_01_01",new Vector3(Mathf.Cos(a)*8.5f,1.2f,69+Mathf.Sin(a)*8.5f),sanctuary,.45f,-a*Mathf.Rad2Deg,null,false);
        }
        Lamp("Alba sobre el altar",new Vector3(0,7,70),new Color(1,.69f,.35f),12000,22,sanctuary);
    }
    static void Boundaries()
    {
        // Solid, art-covered perimeter prevents bypassing the two progression gates.
        foreach(int s in new[]{-1,1})
        {
            Block("Límite rocoso lateral",new Vector3(s*19,2,22),new Vector3(2,5,125),darkStone,forest);
            for(int i=0;i<28;i++)
            {
                float z=-40+i*4.6f;float x=s*UnityEngine.Random.Range(20,32);
                Art("sm_Tree_0"+(i%3+1)+"_01",new Vector3(x,0,z),forest,UnityEngine.Random.Range(.8f,1.25f),UnityEngine.Random.Range(0,360),null,false);
                if(i%2==0)Art("sm_GroundRocks_01_01",new Vector3(s*18,0,z),forest,1,0,new Vector3(5,3.8f,6),false);
            }
            foreach(float z in new[]{12f,46f})
            {
                Block("Muro del umbral",new Vector3(s*11,2.4f,z),new Vector3(15,4.8f,1.2f),darkStone,forest);
                for(int i=0;i<5;i++)Art("sm_ChapelWall_01_01",new Vector3(s*(5+i*2.5f),0,z-.7f),forest,.9f,90);
            }
        }
        Block("Límite sur",new Vector3(0,1.8f,-41),new Vector3(40,4,2),darkStone,forest);
        Block("Límite norte",new Vector3(0,3,85),new Vector3(40,6,2),darkStone,forest);
        for(int i=0;i<10;i++){Art("sm_Tree_02_01",new Vector3(-30+i*7,0,89),forest,1.1f,i*23,null,false);Art("sm_BushGroup_01_01",new Vector3(-17+i*3.6f,0,-39),forest,1.2f,i*42,null,false);}
    }
    static void Brazier(Vector3 foot,Transform parent)
    {
        Art("SM_Torch_01_01",foot,parent,1,0,null,false);
        var orb=GameObject.CreatePrimitive(PrimitiveType.Sphere);orb.name="Brasa visual · sin audio";orb.transform.SetParent(parent);orb.transform.position=foot+Vector3.up*1.75f;orb.transform.localScale=new Vector3(.18f,.4f,.18f);orb.GetComponent<Renderer>().sharedMaterial=gold;UnityEngine.Object.DestroyImmediate(orb.GetComponent<Collider>());
        Lamp("Luz cálida del brasero",foot+Vector3.up*1.9f,Amber,1800,8,parent);
    }
    static GuardianInteractable Node(string name,InteractionKind kind,int stage,int order,Vector3 position,Transform parent)
    {
        var o=new GameObject(name);o.transform.SetParent(parent);o.transform.position=position;
        var n=o.AddComponent<GuardianInteractable>();n.kind=kind;n.stage=stage;n.order=order;n.displayName=name;
        var c=o.AddComponent<SphereCollider>();c.radius=.55f;
        var visual=GameObject.CreatePrimitive(PrimitiveType.Sphere);visual.name="Núcleo luminoso";visual.transform.SetParent(o.transform,false);visual.transform.localScale=Vector3.one*.3f;visual.GetComponent<Renderer>().sharedMaterial=kind==InteractionKind.Sequence?gold:cyan;UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
        n.visual=visual.transform;n.glow=Lamp("Luz del sello",position,Cyan,650,4,o.transform);
        nodes.Add(n);return n;
    }
    static void Way(Vector3 p,int stage,GuardianInteractable wait=null)
    {
        var t=Group("Guía · "+stage+" · "+route.Count,gameplay);t.position=p;route.Add(new GuardianGuidePoint{point=t,stage=stage,waitFor=wait});
    }
    static GameObject Gate(Vector3 p)
    {
        var g=Group("Sello del umbral · se abre al liberar",gameplay);g.position=p;
        var c=g.gameObject.AddComponent<BoxCollider>();c.center=new Vector3(0,2,0);c.size=new Vector3(7,4,.7f);
        for(int i=0;i<11;i++)Block("Filamento de la barrera",p+new Vector3(-3+i*.6f,2,0),new Vector3(.045f,4,.045f),cyan,g,false);
        return g.gameObject;
    }
    static Transform Guardian(int index,string name,Vector3 foot,Transform parent,out GuardianInteractable node)
    {
        var root=Group(name,parent);root.position=foot;
        Art("sm_ChapelColumnPedestal_01_01",foot,root,.75f,0,new Vector3(1.5f,.55f,1.5f));
        var statue=Art(index==1?"sm_GraveSculpture_02_01":"sm_GraveSculpture_01_01",foot+Vector3.up*.55f,root,index==1?1.6f:.85f,180);
        node=Node(name,InteractionKind.Guardian,index,0,foot+new Vector3(0,1.7f,-.75f),root);
        // Standing rings make the captive silhouettes legible against the stone architecture.
        var ring=Group("Vínculo de cautiverio",root);
        var lr=ring.gameObject.AddComponent<LineRenderer>();lr.sharedMaterial=cyan;lr.useWorldSpace=false;lr.loop=true;lr.widthMultiplier=.035f;lr.positionCount=72;
        for(int i=0;i<72;i++){float a=i*Mathf.PI*2/72;lr.SetPosition(i,new Vector3(Mathf.Cos(a)*1.3f,1.7f+Mathf.Sin(a)*1.3f,-.1f));}
        node.captivity=ring.gameObject;
        return statue.transform;
    }
    static void Gameplay()
    {
        var director=gameplay.gameObject.AddComponent<GuardianLevel>();
        var spawn=Group("Inicio · mirar hacia las ruinas",gameplay);spawn.position=new Vector3(2,.12f,-37);spawn.rotation=Quaternion.Euler(0,0,0);
        var playerGO=new GameObject("Jugador");playerGO.transform.SetParent(gameplay);playerGO.transform.SetPositionAndRotation(spawn.position,spawn.rotation);
        var cc=playerGO.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.28f;cc.center=Vector3.up*.9f;cc.stepOffset=.32f;cc.slopeLimit=45;cc.skinWidth=.035f;
        var player=playerGO.AddComponent<GuardianPlayer>();player.spawnPoint=spawn;
        var cameraGO=new GameObject("Mirada");cameraGO.transform.SetParent(playerGO.transform,false);cameraGO.transform.localPosition=new Vector3(0,1.65f,0);cameraGO.tag="MainCamera";
        var cam=cameraGO.AddComponent<Camera>();cam.fieldOfView=70;cam.nearClipPlane=.06f;cam.farClipPlane=230;cameraGO.AddComponent<HDAdditionalCameraData>();cameraGO.AddComponent<AudioListener>();player.viewCamera=cam;
        director.player=player;director.spawnPoint=spawn;
        var m0=Node("Fragmento del jardín",InteractionKind.Memory,0,0,new Vector3(-10,1.15f,-16),garden);
        var m1=Node("Fragmento de la raíz",InteractionKind.Memory,0,1,new Vector3(10,1.15f,-10),garden);
        var m2=Node("Fragmento de la memoria",InteractionKind.Memory,0,2,new Vector3(-8,1.15f,-1),garden);
        foreach(var m in new[]{m0,m1,m2})Art("sm_ChapelColumnBase_01_01",new Vector3(m.transform.position.x,0,m.transform.position.z),garden,.6f,0,new Vector3(.9f,.8f,.9f));
        var s0=Node("Sello I · origen",InteractionKind.Sequence,1,0,new Vector3(-4.2f,1.3f,22),crypt);
        var s1=Node("Sello II · memoria",InteractionKind.Sequence,1,1,new Vector3(4.2f,1.3f,29),crypt);
        var s2=Node("Sello III · renacer",InteractionKind.Sequence,1,2,new Vector3(-4.2f,1.3f,35),crypt);
        foreach(var n in new[]{s0,s1,s2})
        {
            var p=n.transform.position;Art("sm_ChapelColumnPedestal_01_01",new Vector3(p.x,0,p.z),crypt,.6f,0,new Vector3(1.1f,.9f,1.1f));
            for(int j=0;j<=n.order;j++)Block("Marca de orden "+(j+1),p+new Vector3((j-n.order*.5f)*.19f,.65f,0),new Vector3(.045f,.25f,.045f),gold,crypt,false);
        }
        GuardianInteractable g0,g1,g2;
        var v0=Guardian(0,"Aren · guardián de la brasa",new Vector3(0,0,5),garden,out g0);
        var v1=Guardian(1,"Nara · guardiana del eco",new Vector3(0,0,42),crypt,out g1);
        var v2=Guardian(2,"Elian · guardián del alba",new Vector3(0,1.2f,70),sanctuary,out g2);
        var exit=Node("Regresar la luz al umbral",InteractionKind.Exit,3,0,new Vector3(0,2.8f,80),sanctuary);
        director.guardianVisuals=new[]{v0,v1,v2};director.gates=new[]{Gate(new Vector3(0,0,12)),Gate(new Vector3(0,0,46))};
        Way(new Vector3(3,2,-31),0);Way(new Vector3(0,2,-22),0);Way(new Vector3(-8,2,-18),0);Way(m0.transform.position+Vector3.up*.9f,0,m0);
        Way(new Vector3(0,2,-17),0);Way(new Vector3(8,2,-13),0);Way(m1.transform.position+Vector3.up*.9f,0,m1);Way(new Vector3(0,2,-7),0);Way(m2.transform.position+Vector3.up*.9f,0,m2);Way(new Vector3(0,2,1),0);Way(g0.transform.position+Vector3.up*.5f,0,g0);
        Way(new Vector3(0,2,10),1);Way(new Vector3(0,2,17),1);Way(s0.transform.position+Vector3.up*.8f,1,s0);Way(new Vector3(0,2,25),1);Way(s1.transform.position+Vector3.up*.8f,1,s1);Way(new Vector3(0,2,32),1);Way(s2.transform.position+Vector3.up*.8f,1,s2);Way(new Vector3(0,2,39),1);Way(g1.transform.position+Vector3.up*.5f,1,g1);
        Way(new Vector3(0,2,45),2);Way(new Vector3(0,2,51),2);Way(new Vector3(0,3.2f,59),2);Way(new Vector3(0,3.2f,65),2);Way(g2.transform.position+Vector3.up*.6f,2,g2);Way(new Vector3(0,3.5f,75),3);Way(exit.transform.position+Vector3.up*.5f,3,exit);
        var wisp=Group("Lumbre · guía voladora",gameplay);wisp.position=new Vector3(2,2,-33);
        var orb=GameObject.CreatePrimitive(PrimitiveType.Sphere);orb.name="Corazón de Lumbre";orb.transform.SetParent(wisp,false);orb.transform.localScale=Vector3.one*.2f;orb.GetComponent<Renderer>().sharedMaterial=cyan;UnityEngine.Object.DestroyImmediate(orb.GetComponent<Collider>());
        var trail=wisp.gameObject.AddComponent<TrailRenderer>();trail.sharedMaterial=cyan;trail.time=1.5f;trail.startWidth=.11f;trail.endWidth=0;trail.minVertexDistance=.04f;
        var ps=wisp.gameObject.AddComponent<ParticleSystem>();var main=ps.main;main.startLifetime=1.2f;main.startSpeed=.22f;main.startSize=.055f;main.startColor=Cyan;main.simulationSpace=ParticleSystemSimulationSpace.World;var em=ps.emission;em.rateOverTime=15;var sh=ps.shape;sh.shapeType=ParticleSystemShapeType.Sphere;sh.radius=.18f;ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=cyan;
        director.wisp=wisp;director.wispLight=Lamp("Aura de Lumbre",wisp.position,Cyan,950,5,wisp);director.guidePoints=route.ToArray();director.interactions=nodes.ToArray();
    }
    [MenuItem("Guardianes/Verificar escena")]
    public static void Audit()
    {
        var scene=SceneManager.GetActiveScene();var all=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        int missing=all.Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        var renderers=all.SelectMany(t=>t.GetComponents<Renderer>()).ToArray();
        int invalid=renderers.Sum(r=>r.sharedMaterials.Count(m=>!m||!m.shader||m.shader.name=="Hidden/InternalErrorShader"));
        var director=UnityEngine.Object.FindFirstObjectByType<GuardianLevel>();
        string report="Scene: "+scene.path+"\nObjects: "+all.Length+"\nRenderers: "+renderers.Length+"\nMissing scripts: "+missing+"\nInvalid materials: "+invalid+"\nAudioSources: "+all.Sum(t=>t.GetComponents<AudioSource>().Length)+"\nAudioListeners: "+all.Sum(t=>t.GetComponents<AudioListener>().Length)+"\nInteractions: "+(director?director.interactions.Length:0)+"\nGuide points: "+(director?director.guidePoints.Length:0)+"\n";
        Directory.CreateDirectory("CodexBackups");File.WriteAllText("CodexBackups/GuardianAudit.txt",report);Debug.Log(report);
    }

    static void PolishScene()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Polish requires Edit mode.");
        var director=UnityEngine.Object.FindFirstObjectByType<GuardianLevel>();if(!director)throw new InvalidOperationException("Abrir la escena de guardianes.");
        director.guideSpeed=4.8f;
        // Connect the entrance arch to its supports; scanned column pivots vary by model.
        foreach(var t in SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()))
        {
            if(!t.name.StartsWith("sm_ChapelColumn_01_0")||!t.GetComponent<LODGroup>())continue;
            var pb=t.parent;if(!pb)continue;
            bool entry=Mathf.Abs(t.position.z+34)<2;
            bool portal=pb.name=="Umbral de la cripta"||pb.name=="Salida al santuario";
            if(!entry&&!portal)continue;
            var bounds=Bounds(t.gameObject);var foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            var s=t.localScale;s.y*=3.4f/bounds.size.y;t.localScale=s;bounds=Bounds(t.gameObject);
            t.position+=foot-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        }
        foreach(var node in director.interactions)if(node.captivity)node.captivity.transform.localPosition=Vector3.zero;
        var volume=UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).First(v=>v.isGlobal);
        var profile=volume.sharedProfile;
        if(profile.TryGet<HDRISky>(out var hdri))hdri.active=false;
        if(!profile.TryGet<GradientSky>(out var gradient)){gradient=profile.Add<GradientSky>(true);AssetDatabase.AddObjectToAsset(gradient,profile);}
        gradient.top.value=new Color(.12f,.22f,.31f);gradient.middle.value=new Color(.55f,.46f,.34f);gradient.bottom.value=new Color(.16f,.20f,.18f);gradient.exposure.value=10;gradient.gradientDiffusion.value=.7f;
        profile.TryGet<VisualEnvironment>(out var env);env.skyType.value=(int)SkyType.Gradient;
        profile.TryGet<Exposure>(out var exp);exp.mode.value=ExposureMode.Fixed;exp.fixedExposure.value=10.3f;exp.compensation.value=0;
        if(!profile.TryGet<MotionBlur>(out var motion)){motion=profile.Add<MotionBlur>(true);AssetDatabase.AddObjectToAsset(motion,profile);}motion.intensity.value=0;
        var sun=RenderSettings.sun;sun.intensity=4500;sun.color=new Color(1,.78f,.5f);
        var camera=director.player.viewCamera.GetComponent<HDAdditionalCameraData>();camera.antialiasing=HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
        if(!GameObject.Find("06 · VEGETACIÓN Y DETALLES"))
        {
            var details=Group("06 · VEGETACIÓN Y DETALLES");
            UnityEngine.Random.InitState(3017);
            foreach(var p in new[]{new Vector3(-8,0,-29),new Vector3(10,0,-27),new Vector3(-12,0,3),new Vector3(12,0,5)})
                Art("sm_Tree_02_01",p,details,.9f,UnityEngine.Random.Range(0,360),null,true);
            for(int i=0;i<110;i++)
            {
                float side=i%2==0?-1:1;float x=side*UnityEngine.Random.Range(6.5f,17.6f);float z=UnityEngine.Random.Range(-36,9);
                if(NearNode(x,z))continue;
                Art(i%5==0?"sm_Fern_01_02":i%3==0?"sm_Grass_01_01":"sm_Bush_01_02",new Vector3(x,0,z),details,UnityEngine.Random.Range(.65f,1.25f),UnityEngine.Random.Range(0,360),null,false);
            }
            for(int i=0;i<30;i++)
            {
                float side=i%2==0?-1:1;float z=UnityEngine.Random.Range(59,81);
                Art(i%3==0?"sm_Fern_01_01":"sm_Bush_01_01",new Vector3(side*UnityEngine.Random.Range(8,12),1.2f,z),details,UnityEngine.Random.Range(.5f,.9f),i*37,null,false);
            }
            Art("sm_FallenTree_01_01_low",new Vector3(12,0,-21),details,.65f,-35,null,false);
            Art("sm_Rubble_01_02",new Vector3(-12.5f,0,-8),details,.9f,35,null,false);
            Art("sm_Rubble_01_01",new Vector3(12,0,-3),details,.8f,65,null,false);
            for(int i=0;i<14;i++)
            {
                float z=-32+i*2.8f;float side=i%2==0?-1:1;
                Art("sm_GroundStones_01_01",new Vector3(side*2.4f,-.03f,z),details,UnityEngine.Random.Range(.3f,.5f),i*47,null,false);
            }
            var local=Group("Adaptación visual · interior",details).gameObject;local.transform.position=new Vector3(0,2.7f,29);
            var box=local.AddComponent<BoxCollider>();box.isTrigger=true;box.size=new Vector3(14,5.3f,30);
            var v=local.AddComponent<Volume>();v.isGlobal=false;v.priority=20;v.blendDistance=3;
            var ip=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(ip,Root+"/Settings/Interior de la cripta.asset");v.sharedProfile=ip;
            var ie=ip.Add<Exposure>(true);ie.mode.value=ExposureMode.Fixed;ie.fixedExposure.value=8;ie.compensation.value=0;AssetDatabase.AddObjectToAsset(ie,ip);
        }
        if(!GameObject.Find("Guía · rodeo del guardián 0"))
        {
            var refined=new List<GuardianGuidePoint>();
            foreach(var point in director.guidePoints)
            {
                if(point.stage==1&&refined.All(p=>p.stage!=1))AddDetour(refined,director.transform,1,new Vector3(2,2,5),"0");
                if(point.stage==2&&refined.All(p=>p.stage!=2))AddDetour(refined,director.transform,2,new Vector3(2,2,42),"1");
                if(point.stage==3&&refined.All(p=>p.stage!=3))AddDetour(refined,director.transform,3,new Vector3(2,3.5f,70),"2");
                if(point.stage==0&&point.waitFor&&point.waitFor.kind==InteractionKind.Memory&&point.waitFor.order==2)
                {var t=Group("Guía · rodeo de la columna",director.transform);t.position=new Vector3(0,2,-3);refined.Add(new GuardianGuidePoint{stage=0,point=t});}
                refined.Add(point);
            }
            director.guidePoints=refined.ToArray();
        }
        if(!GameObject.Find("07 · FUEGO Y LUZ EN MOVIMIENTO"))
        {
            var details=Group("07 · FUEGO Y LUZ EN MOVIMIENTO");
            // Three bays in the scanned chapel arch need two internal supports.
            foreach(var portal in new[]{new Vector3(2,0,-34),new Vector3(0,0,12),new Vector3(0,0,46)})
                foreach(int side in new[]{-1,1})Art("sm_ChapelColumn_01_01",portal+new Vector3(side*1.15f,0,0),details,1,0,new Vector3(.58f,3.4f,.58f));
            foreach(int side in new[]{-1,1})Art("sm_ChapelColumn_01_01",new Vector3(side*1.78f,1.2f,75),details,1,0,new Vector3(.65f,3.85f,.65f));
            var fireAsset=AssetDatabase.LoadAssetAtPath<GameObject>(Kit+"Effects/Fire_01/SM_Fire_01_01_Torch.prefab");
            foreach(var marker in SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()).Where(t=>t.name=="Brasa visual · sin audio").ToArray())
            {
                marker.gameObject.SetActive(false);
                var fx=(GameObject)PrefabUtility.InstantiatePrefab(fireAsset);fx.name="Fuego visual · sin audio";fx.transform.SetParent(details,false);fx.transform.position=marker.position;fx.transform.localScale=Vector3.one*.5f;
                foreach(var audio in fx.GetComponentsInChildren<AudioSource>(true))UnityEngine.Object.DestroyImmediate(audio);
            }
            var texture=new Texture2D(32,32,TextureFormat.RGBA32,false){name="Particula suave",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color[1024];for(int y=0;y<32;y++)for(int x=0;x<32;x++){float d=Vector2.Distance(new Vector2(x+.5f,y+.5f),new Vector2(16,16))/16;float a=Mathf.Pow(Mathf.Clamp01(1-d),2);pixels[y*32+x]=new Color(1,1,1,a);}
            texture.SetPixels(pixels);texture.Apply();AssetDatabase.CreateAsset(texture,Root+"/Materials/Particula suave.asset");
            var soft=new Material(Shader.Find("HDRP/Unlit")){name="Estela suave de Lumbre"};soft.SetFloat("_SurfaceType",1);soft.SetFloat("_BlendMode",1);soft.SetFloat("_ZWrite",0);soft.SetFloat("_CullMode",0);soft.SetFloat("_DoubleSidedEnable",1);soft.SetTexture("_UnlitColorMap",texture);soft.SetColor("_UnlitColor",Cyan);soft.SetColor("_EmissiveColor",Cyan*3200);HDMaterial.ValidateMaterial(soft);AssetDatabase.CreateAsset(soft,Root+"/Materials/Estela suave de Lumbre.mat");
            director.wisp.GetComponent<ParticleSystemRenderer>().sharedMaterial=soft;director.wisp.GetComponent<TrailRenderer>().sharedMaterial=soft;
            director.wisp.GetChild(0).localScale=Vector3.one*.12f;
            director.wisp.position+=Vector3.up*.5f;foreach(var p in director.guidePoints)if(p.point)p.point.position+=Vector3.up*.5f;
            var bright=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Luz del vinculo.mat");bright.SetColor("_EmissiveColor",Cyan*3200);EditorUtility.SetDirty(bright);
            profile.TryGet<Bloom>(out var bloom);bloom.intensity.value=.28f;bloom.threshold.value=.35f;
        }
        var fireMaterial=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Fuego ambar.mat");
        if(!fireMaterial)
        {
            fireMaterial=new Material(AssetDatabase.LoadAssetAtPath<Material>(Kit+"Effects/Fire_01/M_FireParticle.mat")){name="Fuego ambar"};
            fireMaterial.SetColor("_UnlitColor",Color.white);fireMaterial.SetColor("_Color",Color.white);
            fireMaterial.SetColor("_EmissiveColorLDR",Color.white);fireMaterial.SetFloat("_UseEmissiveIntensity",1);fireMaterial.SetFloat("_EmissiveIntensity",6000);fireMaterial.SetColor("_EmissiveColor",Color.white*6000);HDMaterial.ValidateMaterial(fireMaterial);
            AssetDatabase.CreateAsset(fireMaterial,Root+"/Materials/Fuego ambar.mat");
        }
        foreach(var fx in SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()).Where(t=>t.name=="Fuego visual · sin audio"))
            foreach(var ps in fx.GetComponentsInChildren<ParticleSystem>()){ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=fireMaterial;var main=ps.main;main.startColor=Color.white;}
        if(!GameObject.Find("Cubierta continua de la cripta"))
        {
            var room=SceneManager.GetActiveScene().GetRootGameObjects().First(g=>g.name.StartsWith("02 ·"));
            stone=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Piedra del camino.mat");darkStone=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Piedra de contencion.mat");
            foreach(Transform child in room.transform)if(child.name.StartsWith("sm_CryptCeiling_"))child.gameObject.SetActive(false);
            Block("Cubierta continua de la cripta",new Vector3(0,5.55f,29),new Vector3(16.4f,.6f,34),darkStone,room.transform);
            var border=SceneManager.GetActiveScene().GetRootGameObjects().First(g=>g.name.StartsWith("04 ·"));
            foreach(Transform t in border.transform)
            {
                if(t.name=="Límite rocoso lateral"){var p=t.position;p.y=1.5f;t.position=p;var s=t.localScale;s.y=3;t.localScale=s;}
                if(t.name=="Límite norte"){t.position=new Vector3(0,1.6f,85);t.localScale=new Vector3(40,3.2f,2);}
            }
            for(int i=0;i<12;i++)Art("sm_ChapelWall_01_0"+(i%3+1),new Vector3(-14+i*2.5f,.3f,84.1f),border.transform,.8f,90);
        }
        EditorUtility.SetDirty(profile);EditorUtility.SetDirty(director);AssetDatabase.SaveAssets();
        if(File.Exists(ScenePath))EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),ScenePath);
        File.WriteAllText("CodexBackups/GuardianPolish.txt","Lighting, vegetation, captivity rings and guide detours applied.");
    }
    static void AddDetour(List<GuardianGuidePoint> points,Transform parent,int stage,Vector3 p,string suffix)
    {
        var a=Group("Guía · rodeo del guardián "+suffix,parent);a.position=p;points.Add(new GuardianGuidePoint{stage=stage,point=a});
        var b=Group("Guía · regreso al sendero "+suffix,parent);b.position=p+Vector3.forward*3;points.Add(new GuardianGuidePoint{stage=stage,point=b});
    }
}
