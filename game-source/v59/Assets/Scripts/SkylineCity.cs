using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Builds a stylized Manhattan district around the launch roof.
public static class SkylineCity
{
    const int AnchorLayer = 8;
    const int BaysPerTile = 8;

    sealed class Geometry
    {
        public readonly List<Vector3> Vertices = new();
        public readonly List<Vector3> Normals = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<int> Triangles = new();

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float tilesWide, float tilesHigh, Vector2 offset = default)
        {
            int n = Vertices.Count;
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c); Vertices.Add(d);
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            for (int i = 0; i < 4; i++) Normals.Add(normal);
            Uvs.Add(offset);
            Uvs.Add(offset + new Vector2(0, tilesHigh));
            Uvs.Add(offset + new Vector2(tilesWide, tilesHigh));
            Uvs.Add(offset + new Vector2(tilesWide, 0));
            Triangles.Add(n); Triangles.Add(n + 1); Triangles.Add(n + 2);
            Triangles.Add(n); Triangles.Add(n + 2); Triangles.Add(n + 3);
        }

        public void Flush(Transform parent, Material material)
        {
            if (Vertices.Count == 0) return;
            var mesh = new Mesh { name = material.name };
            if (Vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetTriangles(Triangles, 0);
            mesh.UploadMeshData(true);
            var obj = new GameObject(material.name);
            obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var render = obj.AddComponent<MeshRenderer>();
            render.sharedMaterial = material;
            render.shadowCastingMode = ShadowCastingMode.Off;
            render.receiveShadows = false;
        }
    }

    sealed class District
    {
        readonly Transform root;
        readonly Dictionary<Material, Geometry>[] blocks = new Dictionary<Material, Geometry>[9];
        Dictionary<Material, Geometry> batch;
        readonly Material[] facades;
        readonly Material roof, concrete, asphalt, paint, bronze, green, river, brick, steel, wood, amber, cyan;
        readonly Material red, glassTrim, darkTrim, landingLight, equipmentMat, grassEdge, lightPool;
        readonly System.Random random = new(441);

        public District()
        {
            root = new GameObject("Manhattan | city blocks").transform;
            for (int i = 0; i < blocks.Length; i++) blocks[i] = new();
            batch = blocks[4];
            roof = Solid("Roof tar", new Color(.19f, .21f, .25f));
            roof.mainTexture = GrainTile("Roof tar detail", 17, .14f);
            concrete = Solid("Sidewalk limestone", new Color(.40f, .39f, .39f));
            asphalt = Solid("Street asphalt", new Color(.105f, .116f, .155f));
            asphalt.mainTexture = GrainTile("Asphalt aggregate", 73, .19f);
            asphalt.SetFloat("_WetRoad",1f);
            lightPool = new Material(Resources.Load<Shader>("SkylineCityPool")) { name = "Baked warm street light pools" };
            paint = Solid("Crosswalk ivory", new Color(.73f, .66f, .51f));
            bronze = Solid("Road divider yellow", new Color(.83f, .51f, .13f));
            green = Solid("Park green", new Color(.17f, .29f, .26f));
            river = Solid("Hudson blue", new Color(.13f, .24f, .35f), .45f);
            river.SetFloat("_Water",1f);
            brick = Solid("Warm brick trim", new Color(.47f, .26f, .21f));
            steel = Solid("Dark steel trim", new Color(.16f, .20f, .25f), .35f);
            wood = Solid("Rooftop table wood", new Color(.43f, .26f, .17f), .08f);
            wood.mainTexture = GrainTile("Fine wood streaks", 41, .18f, true);
            amber = Solid("Warm sign lights", new Color(1f, .59f, .21f), 0f, .55f);
            cyan = Solid("Cool sign lights", new Color(.28f, .67f, .85f), 0f, .35f);
            red = Solid("Signal red", new Color(.81f, .19f, .13f), 0f, .40f);
            glassTrim = Solid("Blue metal glazing", new Color(.19f, .29f, .39f), .61f);
            darkTrim = Solid("Black painted frames", new Color(.105f, .125f, .148f), .10f);
            landingLight = Solid("Rooftop guide lines", new Color(.92f, .62f, .26f), 0f, .19f);
            equipmentMat = Solid("Charcoal work surface", new Color(.09f, .105f, .14f));
            grassEdge = Solid("Darker park canopy", new Color(.11f, .235f, .195f));
            facades = new[] {
                Facade("Brownstone", new Color(.53f,.34f,.29f), new Color(.17f,.23f,.33f), 11),
                Facade("Art deco limestone", new Color(.59f,.55f,.49f), new Color(.20f,.24f,.32f), 23),
                Facade("Blue glass", new Color(.27f,.40f,.51f), new Color(.12f,.25f,.40f), 37),
                Facade("Charcoal concrete", new Color(.34f,.33f,.36f), new Color(.12f,.20f,.29f), 53),
                Facade("Terracotta", new Color(.60f,.41f,.34f), new Color(.19f,.24f,.30f), 71),
                Facade("Silver glass", new Color(.42f,.48f,.55f), new Color(.18f,.31f,.45f), 97)
            };
        }

        static Material Solid(string name, Color color, float metal = 0f, float glow = 0f)
        {
            var shader = Resources.Load<Shader>("SkylineCity") ?? Shader.Find("Skyline/City");
            var material = new Material(shader) { name = name, color = color };
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Glossiness", metal > 0 ? .38f : .10f);
            if (glow > 0)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * glow);
            }
            return material;
        }

        static int Hash(int a, int b, int seed)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + seed * 144269);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (int)((h ^ (h >> 16)) & 0x7fffffffu);
            }
        }

        static Texture2D Tile(string name, int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, true) {
                name = name, wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear, anisoLevel = 2
            };
        }
        static Texture2D GrainTile(string name, int seed, float contrast, bool woodGrain = false)
        {
            const int size = 64;
            var t = Tile(name,size);
            var pixels = new Color32[size*size];
            for (int y=0;y<size;y++)
            for (int x=0;x<size;x++)
            {
                float grit = (Hash(x,y,seed)%100)/100f;
                float broad = (Hash(x/4,y/4,seed)%100)/100f;
                if (woodGrain) broad = (Hash(0,y,seed)%100)/100f;
                float light = 1f-contrast*(grit*.30f+broad*.70f);
                pixels[y*size+x]=new Color(light,light,light,1f);
            }
            t.SetPixels32(pixels);
            t.Apply(true,true);
            return t;
        }

        // Every tile holds eight different rooms across and up
        static Material Facade(string name, Color wall, Color glass, int seed)
        {
            const int bay = 32, size = bay * BaysPerTile;
            var texture = Tile(name+" facade",size);
            var glowMap = Tile(name+" rooms",size);
            var surface = new Color32[size*size];
            var lighting = new Color32[size*size];
            bool glassTower=seed==37 || seed==97;
            bool limestone=seed==23 || seed==53;
            int edge=glassTower ? 3 : limestone ? 5 : 6;
            int sill=glassTower ? 4 : 7;
            int lintel=glassTower ? 29 : limestone ? 27 : 25;
            for (int y=0;y<size;y++)
            for (int x=0;x<size;x++)
            {
                int col=x%bay, row=y%bay, room=Hash(x/bay,y/bay,seed);
                float speckle=(Hash(x,y,seed)%23)/260f;
                float roomShade=.86f+(room%13)/100f;
                Color color=wall*(roomShade+speckle);
                Color emission=Color.black;
                float glazing=0;
                if (row<=2 || row==31) color*=row==1 ? 1.16f : .79f;
                if (col<=1 || col>=30) color*=col==1 ? 1.06f : .83f;
                if (!glassTower && !limestone && row%5==2) color*=.80f;
                if (!glassTower && !limestone && (col+((row/5)%2)*7)%14==2) color*=.91f;
                if (col>=edge && col<bay-edge && row>=sill && row<=lintel)
                {
                    bool rim=col==edge || col==bay-edge-1 || row==sill || row==lintel;
                    bool bars=col==15 || (limestone && row==lintel-5);
                    float reveal=Mathf.Min(Mathf.Min(col-edge,bay-edge-1-col),Mathf.Min(row-sill,lintel-row));
                    if (rim) color=wall*(row==sill || col==edge ? 1.16f : .57f);
                    else if (bars) color=Color.Lerp(wall,glass,.42f)*.68f;
                    else
                    {
                        glazing=.84f;
                        float reflected=Mathf.Sin((row+col*.25f)*.24f)*.10f+row/70f;
                        color=glass*(.69f+reflected+speckle) * (reveal<2 ? .72f : 1f);
                        bool lampOn=(room%19) < (glassTower ? 6 : 8);
                        if (lampOn)
                        {
                            Color lamp=(room%5) switch {
                                0=>new Color(.70f,.76f,.74f),
                                1=>new Color(.92f,.63f,.28f),
                                2=>new Color(.98f,.79f,.51f),
                                3=>new Color(.96f,.71f,.40f),
                                _=>new Color(.88f,.58f,.33f)
                            };
                            bool curtain=(room&32)!=0 && (col<edge+4 || col>bay-edge-5);
                            bool blind=(room&64)!=0 && row>lintel-7 && row%3==0;
                            float inner=curtain ? .37f : blind ? .56f : Mathf.Lerp(.50f,1f,Mathf.Clamp01((row-sill)/9f));
                            if (reveal<2) inner*=.77f;
                            color=lamp*(inner*.63f+speckle);
                            emission=lamp*(inner*.64f);
                        }
                    }
                }
                color.a=glazing;
                surface[y*size+x]=color;
                lighting[y*size+x]=emission;
            }
            texture.SetPixels32(surface);
            texture.Apply(true,true);
            glowMap.SetPixels32(lighting);
            glowMap.Apply(true,true);
            var material=Solid(name,Color.white,glassTower ? .37f : .14f);
            material.mainTexture=texture;
            material.SetColor("_EmissionColor",Color.white);
            material.SetTexture("_EmissionMap",glowMap);
            material.SetFloat("_Facade",1f);
            return material;
        }

        Geometry For(Material m)
        {
            if (!batch.TryGetValue(m, out var geo)) batch[m] = geo = new Geometry();
            return geo;
        }

        void Sides(Vector3 a, Vector3 b, Material wall, bool bays)
        {
            var g=For(wall);
            float tiles=1f/BaysPerTile;
            float u=bays ? Mathf.Max(tiles,Mathf.Round((b.x-a.x)/3.05f)*tiles) : 1f;
            float v=bays ? Mathf.Max(tiles,Mathf.Round((b.y-a.y)/3.25f)*tiles) : 1f;
            float z=bays ? Mathf.Max(tiles,Mathf.Round((b.z-a.z)/3.05f)*tiles) : 1f;
            var offset=bays ? new Vector2(Hash((int)a.x,(int)a.z,13)%8,Hash((int)a.z,(int)a.y,31)%8)*tiles : Vector2.zero;
            var offsetB=bays ? offset+new Vector2(3,5)*tiles : Vector2.zero;
            g.Quad(a,new(a.x,b.y,a.z),new(b.x,b.y,a.z),new(b.x,a.y,a.z),u,v,offset);
            g.Quad(new(b.x,a.y,b.z),b,new(a.x,b.y,b.z),new(a.x,a.y,b.z),u,v,offsetB);
            g.Quad(new(b.x,a.y,a.z),new(b.x,b.y,a.z),b,new(b.x,a.y,b.z),z,v,offsetB);
            g.Quad(new(a.x,a.y,b.z),new(a.x,b.y,b.z),new(a.x,b.y,a.z),a,z,v,offset);
        }

        void Box(Vector3 center, Vector3 size, Material material, bool solid = false, Material lid = null, bool bays = false)
        {
            var a = center - size * .5f;
            var b = center + size * .5f;
            Sides(a, b, material, bays);
            var g = For(lid ? lid : material);
            bool groundGrain=material==roof || material==asphalt || lid==roof;
            float grainU=groundGrain ? Mathf.Max(1f,size.x/3f) : 1f;
            float grainV=groundGrain ? Mathf.Max(1f,size.z/3f) : 1f;
            g.Quad(new(a.x,b.y,a.z), new(a.x,b.y,b.z), b, new(b.x,b.y,a.z), grainU, grainV);
            g.Quad(a, new(b.x,a.y,a.z), new(b.x,a.y,b.z), new(a.x,a.y,b.z), 1, 1);
            if (!solid) return;
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        void Tube(Vector3 center, float radius, float height, Material material, int segments = 10)
        {
            var g = For(material);
            for (int i = 0; i < segments; i++)
            {
                float a = i * 2f * Mathf.PI / segments, b = (i + 1) * 2f * Mathf.PI / segments;
                Vector3 p = center + new Vector3(Mathf.Cos(a)*radius, 0, Mathf.Sin(a)*radius);
                Vector3 q = center + new Vector3(Mathf.Cos(b)*radius, 0, Mathf.Sin(b)*radius);
                var rise = Vector3.up * height;
                g.Quad(p, p + rise, q + rise, q, 1, 1);
                g.Quad(center + rise, q + rise, p + rise, center + rise, 1, 1);
            }
        }

        void WaterTower(float x, float y, float z)
        {
            for (int a=-1; a<=1; a+=2)
            for (int b=-1; b<=1; b+=2)
                Box(new(x+a*.8f,y+.72f,z+b*.8f), new(.15f,1.44f,.15f), steel);
            Tube(new(x,y+1.35f,z), 1.25f, 1.9f, wood, 12);
            Tube(new(x,y+1.5f,z), 1.28f, .12f, steel, 12);
            Tube(new(x,y+2.9f,z), 1.29f, .12f, steel, 12);
            Tube(new(x,y+3.2f,z), 1.36f, .19f, roof, 12);
        }

        float R(float min, float max) => min + (max-min) * (float)random.NextDouble();

        void Streets()
        {
            Box(new(7,-.18f,0), new(486,.35f,565), asphalt, true);
            Box(new(-276,-.20f,0), new(82,.14f,565), river);
            Box(new(-232,.07f,0), new(8,.42f,565), concrete, true);
            for (int i = -4; i < 4; i++)
            for (int j = -5; j < 5; j++)
            {
                float x = i * 49f + 24.5f, z = j * 47f + 23.5f;
                if (Mathf.Abs(i) <= 2 && Mathf.Abs(j) <= 3)
                {
                    for (int n = -2; n <= 2; n++)
                    {
                        Box(new(x+n*1.1f,.028f,z+6.6f),new(.58f,.025f,2.4f),paint);
                        Box(new(x+6.6f,.028f,z+n*1.1f),new(2.4f,.025f,.58f),paint);
                    }
                }
                Box(new(x,.024f,z+15),new(.2f,.02f,7.5f),bronze);
                Box(new(x+17,.024f,z),new(8.5f,.02f,.2f),bronze);
                if (Mathf.Abs(i) > 2 || Mathf.Abs(j) > 3) continue;
                for(int side=-1;side<=1;side+=2)
                {
                    StreetLight(x+side*7.7f,z+side*7.9f,side);
                    for(int n=0;n<3;n++)
                    {
                        Box(new(x+side*.74f,.019f,z+side*(10.3f+n*3.35f)),new(.10f,.022f,1.43f),paint);
                        Box(new(x+side*(10.8f+n*3.6f),.019f,z+side*.74f),new(1.43f,.022f,.10f),paint);
                    }
                }
                float px = x + (i % 2 == 0 ? 2.4f : -2.4f);
                float pz = z + 14 + R(-4, 3);
                Material finish = (i+j)%3 == 0 ? bronze : i%2 == 0 ? brick : steel;
                StreetCar(px,pz,finish);
            }
        }


        // Trim and scenery use the existing sector meshes. None of these pieces can catch a web.
        void Beam(Vector3 a,Vector3 b,float width,Material material)
        {
            Vector3 axis = b-a;
            if (axis.sqrMagnitude<.0001f) return;
            Vector3 side = Vector3.Cross(axis.normalized,Vector3.forward);
            if(side.sqrMagnitude<.04f) side = Vector3.Cross(axis.normalized,Vector3.up);
            side=side.normalized*width*.5f;
            Vector3 rise = Vector3.Cross(axis.normalized,side.normalized)*width*.5f;
            Geometry g=For(material);
            g.Quad(a+side-rise,b+side-rise,b-side-rise,a-side-rise,1,1);
            g.Quad(a+side+rise,b+side+rise,b+side-rise,a+side-rise,1,1);
            g.Quad(a-side+rise,b-side+rise,b+side+rise,a+side+rise,1,1);
            g.Quad(a-side-rise,b-side-rise,b-side+rise,a-side+rise,1,1);
        }

        void PavementGlow(float x,float z,float w,float d,float height=.016f)
        {
            For(lightPool).Quad(new(x-w*.5f,height,z-d*.5f),new(x-w*.5f,height,z+d*.5f),
                new(x+w*.5f,height,z+d*.5f),new(x+w*.5f,height,z-d*.5f),1,1);
        }

        void StreetCar(float x,float z,Material paint)
        {
            Box(new(x,.41f,z),new(1.76f,.58f,3.83f),paint);
            Box(new(x,.72f,z-.22f),new(1.46f,.34f,1.90f),glassTrim);
            Box(new(x,.902f,z-.22f),new(1.36f,.044f,1.38f),paint);
            Box(new(x,.36f,z+1.93f),new(1.76f,.12f,.09f),steel);
            Box(new(x,.36f,z-1.93f),new(1.76f,.12f,.09f),steel);
            foreach (int side in new[]{-1,1})
            {
                foreach (float wheel in new[]{-1.14f,1.17f})
                {
                    Box(new(x+side*.84f,.22f,z+wheel),new(.22f,.43f,.57f),darkTrim);
                    Box(new(x+side*.961f,.22f,z+wheel),new(.027f,.18f,.24f),steel);
                }
                Box(new(x+side*.60f,.433f,z+1.931f),new(.32f,.11f,.07f),amber);
                Box(new(x+side*.62f,.411f,z-1.931f),new(.27f,.096f,.07f),red);
            }
            PavementGlow(x,z+3.1f,2.4f,3.3f,.011f);
        }

        void Shopfront(float x,float front,float width,int side,int style)
        {
            float baseZ = front+side*.15f;
            float shop = Mathf.Min(width*.28f,5.9f);
            float at = x-width*.24f;
            Material panels = style==4 ? brick : darkTrim;
            Material sign = style==2 || style==5 ? cyan : amber;
            Box(new(at,1.77f,baseZ),new(shop,3.0f,.26f),panels);
            for (int i=-1;i<=1;i++)
            {
                float dx = i*shop*.32f;
                Box(new(at+dx,1.81f,baseZ+side*.142f),new(shop*.266f,2.33f,.027f),i==0 ? glassTrim : steel);
                Box(new(at+dx,2.48f,baseZ+side*.161f),new(shop*.235f,.12f,.022f),sign);
                Box(new(at+dx,1.18f,baseZ+side*.161f),new(shop*.235f,.055f,.022f),steel);
            }
            Box(new(at,3.22f,baseZ+side*.35f),new(shop+.17f,.18f,.82f),panels);
            for(int i=-3;i<=3;i++)
                Box(new(at+i*shop*.135f,3.21f,baseZ+side*.765f),new(shop*.073f,.09f,.018f),sign);
            Box(new(at,3.52f,baseZ),new(shop,.09f,.11f),sign);
            PavementGlow(at,baseZ+side*1.40f,shop+.94f,3.0f,.283f);
        }

        void RoofDetails(float x,float z,float w,float d,float h,int style)
        {
            int seed=Hash(Mathf.RoundToInt(x),Mathf.RoundToInt(z),181);
            float side=(seed&1)==0 ? -1f : 1f;
            float px=x+side*w*.32f, pz=z+d*.28f;
            if(style==0 || style==4)
            {
                // Older residential roofs: planter gravel, shrubs and a little greenhouse.
                Box(new(px,h+.11f,pz),new(4.2f,.21f,3.9f),concrete);
                Box(new(px,h+.226f,pz),new(3.92f,.025f,3.60f),grassEdge);
                for(int n=-1;n<=1;n++)
                {
                    Box(new(px+n*1.19f,h+.33f,pz+.94f),new(.76f,.24f,.83f),brick);
                    Tube(new(px+n*1.19f,h+.45f,pz+.94f),.36f,.36f,green,7);
                }
                Box(new(px,h+.67f,pz-.61f),new(2.30f,.84f,.80f),glassTrim);
                Box(new(px,h+1.1f,pz-.61f),new(2.44f,.13f,.87f),steel);
                Box(new(px,h+.85f,pz-.197f),new(2.2f,.072f,.025f),cyan);
            }
            else
            {
                // Offices: raised HVAC boxes, ducts and removable grille slats.
                for (int i=0;i<2;i++)
                {
                    float cx=px+i*1.42f;
                    Box(new(cx,h+.17f,pz),new(1.29f,.30f,1.70f),concrete);
                    Box(new(cx,h+.67f,pz),new(1.15f,.79f,1.51f),steel);
                    Box(new(cx,h+1.09f,pz),new(1.18f,.048f,1.54f),glassTrim);
                    for (int j=-3;j<=3;j++)
                        Box(new(cx,h+.69f+j*.094f,pz-.765f),new(.89f,.045f,.033f),darkTrim);
                    Tube(new(cx,h+1.12f,pz),.38f,.06f,darkTrim,10);
                }
                Box(new(px+.72f,h+.43f,pz-1.24f),new(2.58f,.39f,.64f),steel);
            }
            // Small rooftop skylight facing the street, separate from the playable roof collider.
            for(int k=-1;k<=1;k++)
                Box(new(x+k*.84f,h+.145f,z-d*.31f),new(.69f,.28f,1.23f),k==0 ? cyan : glassTrim);
        }

        void Crown(float x,float z,float w,float d,float h,bool silver)
        {
            Material glow = silver ? cyan : amber;
            float radius=.47f;
            Material trim = silver ? steel : concrete;
            for(int ring=0;ring<4;ring++)
            {
                float y=h+ring*7.6f;
                float hw=w*(.82f-.16f*ring)*.50f, hd=d*(.84f-.17f*ring)*.50f;
                for(int face=-1;face<=1;face+=2)
                {
                    for(int across=-1;across<=1;across+=2)
                    {
                        float px=x+across*(hw-.35f);
                        Box(new(px,y+3.92f,z+face*(hd+.065f)),new(.44f,6.6f,.16f),trim);
                        Box(new(px,y+4.0f,z+face*(hd+.157f)),new(.082f,6.04f,.039f),glow);
                    }
                    Box(new(x,y+.43f,z+face*(hd+.47f)),new(2f*hw,.092f,.057f),glow);
                    Box(new(x+face*(hw+.47f),y+.43f,z),new(.057f,.092f,2f*hd),glow);
                }
            }
            Tube(new(x,h+33.84f,z),radius,.14f,glow,10);
            Tube(new(x,h+39.10f,z),radius,.13f,glow,10);
            Tube(new(x,h+42.85f,z),radius,.19f,red,10);
        }

        void DeckSlab(Vector3 center,Quaternion rotation,float width,float depth)
        {
            Vector3 x=rotation*(Vector3.right*width*.5f), z=Vector3.forward*depth*.5f;
            Vector3 rise=rotation*Vector3.up;
            For(steel).Quad(center-x-z,center-x+z,center+x+z,center+x-z,1,1);
            foreach (int side in new[]{-1,1})
            {
                Vector3 edge=center+z*side;
                Beam(edge-x-rise*.14f,edge+x-rise*.14f,.38f,steel);
                Beam(edge-x+rise*.05f,edge+x+rise*.05f,.075f,amber);
            }
        }

        void Waterfront()
        {
            // A distant suspension bridge and a second bank give the western skyline depth.
            // Their meshes are set dressing and add no floor, wall or web-anchor colliders.
            batch=blocks[3];
            const float bridgeZ=76f, bridgeDeck=11.2f;
            Box(new(-273,bridgeDeck,bridgeZ),new(88,.62f,5.0f),steel);
            foreach(float side in new[]{-1f,1f})
                Box(new(-273,bridgeDeck+.21f,bridgeZ+side*2.52f),new(88,.14f,.10f),amber);
            // Sloped landings visibly tie the high deck into both riverbanks.
            foreach (float bankSide in new[]{-1f,1f})
            {
                float start=-273+bankSide*44f;
                float end=start+bankSide*18f;
                for(int s=0;s<4;s++)
                {
                    float t=(s+.5f)*.25f;
                    Vector3 middle=new(Mathf.Lerp(start,end,t),Mathf.Lerp(bridgeDeck,.56f,t),bridgeZ);
                    Quaternion tilt=Quaternion.Euler(0,0,-bankSide*30.6f);
                    DeckSlab(middle,tilt,5.23f,4.96f);
                    if (s<3)
                    {
                        float height=middle.y-.55f;
                        Box(new(middle.x,height*.5f,bridgeZ),new(.71f,height,3.8f),concrete);
                    }
                }
            }
            float[] pylons = {-296f,-250f};
            foreach(float px in pylons)
            {
                foreach(float side in new[]{-1f,1f})
                {
                    Box(new(px,14f,bridgeZ+side*2.75f),new(1.50f,29.3f,1.61f),concrete);
                    Box(new(px,28.76f,bridgeZ+side*2.75f),new(1.64f,.17f,1.74f),amber);
                }
                Box(new(px,26.8f,bridgeZ),new(1.42f,.92f,6.53f),steel);
                Box(new(px,19.65f,bridgeZ),new(1.25f,.53f,6.47f),concrete);
            }
            foreach(float side in new[]{-1f,1f})
            {
                float cableZ=bridgeZ+side*2.82f;
                Vector3 previous=new(-317,bridgeDeck+1f,cableZ);
                for(int step=1;step<=24;step++)
                {
                    float x=Mathf.Lerp(-317,-229,step/24f);
                    float y=x<-296 ? Mathf.Lerp(bridgeDeck+1f,28.4f,(x+317)/21f) :
                        x>-250 ? Mathf.Lerp(28.4f,bridgeDeck+1f,(x+250)/21f) :
                        14.15f+14.25f*Mathf.Pow((x+273f)/23f,2f);
                    Vector3 next=new(x,y,cableZ);
                    Beam(previous,next,.11f,steel);
                    if(step%2==0)
                        Box(new(x,(y+bridgeDeck)*.5f,cableZ),new(.064f,Mathf.Max(.20f,y-bridgeDeck),.06f),steel);
                    previous=next;
                }
            }
            for(int n=0;n<9;n++)
            {
                float z=-171+n*43.2f;
                Box(new(-221,.31f,z),new(11.9f,.22f,2.34f),concrete);
                for(int i=0;i<4;i++) Box(new(-216-i*3.2f,.57f,z+.89f),new(.31f,.45f,.34f),steel);
                Box(new(-229,.67f,z+1.33f),new(.12f,.92f,.12f),steel);
                Box(new(-229,1.18f,z+1.33f),new(.13f,.14f,.13f),amber);
            }
            Box(new(-338,-.10f,0),new(40,.33f,520),steel);
            for(int n=0;n<30;n++)
            {
                int id=Hash(n,28,917);
                float z=-241+n*16.8f, h=10+(id%29);
                float x=-342f-(id%17);
                Box(new(x,h*.5f,z),new(11+(id%9),h,10+(id%4)),facades[n%6],false,roof,true);
            }
        }

        // Street and facade details are painted or batched and never alter collision
        void StreetLight(float x, float z, int sign)
        {
            Box(new(x,2.4f,z),new(.12f,4.8f,.12f),darkTrim);
            Box(new(x+sign*.36f,4.67f,z),new(.80f,.11f,.12f),darkTrim);
            Box(new(x+sign*.78f,4.59f,z),new(.34f,.09f,.24f),amber);
            PavementGlow(x-sign*2.52f,z-sign*1.4f,11.0f,9.3f,.023f);
        }

        void FacadeTrim(float x,float z,float w,float d,float h,int style)
        {
            bool glazed=style==2 || style==5;
            Material trim=glazed ? glassTrim : style%2==0 ? brick : concrete;
            for (int side=-1;side<=1;side+=2)
            {
                float front=z+side*(d*.5f+.011f);
                float edge=x+side*(w*.5f+.011f);
                for (int n=-2;n<=2;n+=4)
                {
                    Box(new(x+n*w*.197f,h*.51f,front),new(glazed?.16f:.28f,h*.96f,.10f),trim);
                    Box(new(edge,h*.51f,z+n*d*.197f),new(.10f,h*.96f,glazed?.16f:.29f),trim);
                }
                for(int level=1;level<h/13f;level++)
                {
                    float y=level*13f;
                    Box(new(x,y,front),new(w,.17f,.11f),trim);
                    Box(new(edge,y,z),new(.11f,.17f,d),trim);
                }
                Box(new(x,h-.63f,front),new(w,.26f,.26f),trim);
                Box(new(edge,h-.63f,z),new(.26f,.26f,d),trim);
                var signColor=style==4 ? red : style==3 ? cyan : amber;
                Box(new(x+w*.28f,4.1f,front+side*.12f),new(2.6f,.63f,.25f),darkTrim);
                Box(new(x+w*.28f,4.1f,front+side*.25f),new(2.20f,.30f,.032f),signColor);
                Box(new(x+w*.28f,2.98f,front+side*.35f),new(3.2f,.17f,.74f),darkTrim);
                Shopfront(x,front,w,side,style);
            }

            // Thin fire escapes on the opposite brownstone sides
            if (style!=0 && style!=4) return;
            for (int floor=2;floor<h/3.3f-1;floor++)
            {
                float y=floor*3.3f, rear=z-d*.5f-.44f, side=x-w*.27f;
                Box(new(side,y,rear),new(2.55f,.13f,.80f),darkTrim);
                Box(new(side,y+.66f,rear-.37f),new(2.55f,.085f,.07f),darkTrim);
                for(int n=-2;n<=2;n++)
                    Box(new(side+n*.57f,y+.33f,rear-.37f),new(.052f,.66f,.052f),darkTrim);
                if (floor%2==0) continue;
                for(int n=-1;n<=1;n+=2)
                    Box(new(side+1.07f+n*.19f,y+1.63f,rear),new(.045f,3.2f,.045f),darkTrim);
                for(int n=1;n<9;n++)
                    Box(new(side+1.07f,y+n*.36f,rear),new(.40f,.042f,.044f),darkTrim);
            }
        }

        void Park(float x, float z)
        {
            Box(new(x,.15f,z), new(34,.30f,33), green, true);
            Box(new(x,.32f,z), new(30,.04f,1.9f), concrete);
            Box(new(x,.32f,z), new(1.9f,.04f,30), concrete);
            for (int n = 0; n < 18; n++)
            {
                float tx = x + R(-14,14), tz = z + R(-14,14);
                if (Mathf.Abs(x-tx) < 1.8f || Mathf.Abs(z-tz) < 1.8f) continue;
                Tube(new(tx,.26f,tz),.19f,1.8f,wood,6);
                float crown=R(.8f,1.3f);
                Tube(new(tx,1.65f,tz),crown,1.2f,green,7);
                Tube(new(tx+.12f,2.72f,tz),crown*.70f,.42f,grassEdge,7);
            }
        }

        void Tower(float x,float z,float w,float d,float h,int style, bool large)
        {
            Material face=facades[style%facades.Length];
            Box(new(x,.14f,z),new(35,.28f,34),concrete,true);
            Box(new(x,h*.5f,z),new(w,h,d),face,true,roof,true);
            Box(new(x,h-.16f,z),new(w+.52f,.42f,d+.52f),style==2?steel:concrete,true);
            if (h>38)
            {
                Box(new(x,5.5f,z),new(w+.16f,.26f,d+.16f),concrete);
                Box(new(x,2.2f,z),new(w+.35f,.48f,d+.35f),style%2==0?steel:brick);
            }
            if (!large) return;
            FacadeTrim(x,z,w,d,h,style);
            RoofDetails(x,z,w,d,h,style);
            if (style%3==0)
            {
                WaterTower(x+w*.24f,h+.1f,z-d*.24f);
                Box(new(x-w*.25f,h+.95f,z+d*.19f),new(4.2f,1.9f,3.4f),steel,true);
            }
            else
            {
                float upper=style%2==0? R(4,8):R(6,15);
                Box(new(x,h+upper*.5f,z),new(w*.52f,upper,d*.50f),face,true,roof,true);
                Box(new(x,h+upper,z),new(w*.55f,.34f,d*.53f),concrete,true);
                if (style%3==1)
                {
                    Tube(new(x,h+upper,z),.12f,4,steel,8);
                    Box(new(x,h+upper+4,z),new(.24f,.24f,.24f),amber);
                }
            }
        }

        void Landmark(float x, float z, float w, float d, float h, bool silver)
        {
            Material face = silver ? facades[5] : facades[1];
            Box(new(x,.14f,z),new(35,.28f,34),concrete,true);
            Box(new(x,h*.5f,z),new(w,h,d),face,true,roof,true);
            FacadeTrim(x,z,w,d,h,silver?5:1);
            for (int j = 0; j < 4; j++)
            {
                float baseY=h+j*7.6f;
                float width=w*(.82f-.16f*j), depth=d*(.84f-.17f*j);
                Box(new(x,baseY+3.8f,z),new(width,7.6f,depth),face,true,roof,true);
                Box(new(x,baseY+.25f,z),new(width+.9f,.55f,depth+.9f),silver?steel:concrete,true);
                Box(new(x,baseY+7.35f,z),new(width+.38f,.18f,depth+.38f),silver?cyan:amber);
            }
            Tube(new(x,h+29.8f,z),1.3f,4.7f,silver?steel:concrete,12);
            Tube(new(x,h+34.0f,z),.35f,10f,steel,10);
            Tube(new(x,h+43.5f,z),.48f,.65f,amber,10);
            Crown(x,z,w,d,h,silver);
            RoofDetails(x,z,w,d,h,silver ? 5 : 1);
        }

        void LaunchRoof()
        {
            Box(new(0,.14f,0),new(35,.28f,34),concrete,true);
            Box(new(0,15.92f,0),new(24,31.84f,25),facades[0],true,roof,true);
            Box(new(0,31.92f,0),new(24.4f,.16f,25.4f),roof,true);
            for (int side=-1;side<=1;side+=2)
            {
                Box(new(side*12.03f,32.35f,0),new(.28f,.70f,25.1f),brick,true);
                Box(new(side*12.03f,32.73f,0),new(.42f,.12f,25.4f),concrete);
                Box(new(side*7.25f,32.35f,12.51f),new(9.7f,.70f,.28f),brick,true);
                Box(new(side*7.25f,32.73f,12.51f),new(9.8f,.12f,.42f),concrete);
                Box(new(side*2.35f,32.12f,12.26f),new(.16f,.22f,.45f),amber);
            }
            Box(new(0,32.35f,-12.51f),new(24,.70f,.27f),brick,true);
            Box(new(-7.3f,33.32f,-7.3f),new(5.9f,2.64f,4.5f),brick,true,steel);
            WaterTower(7.7f,32,-7.1f);
            for (int i = 0; i < 5; i++)
                Box(new(0,32.011f,9.3f+i*.55f),new(1.2f,.016f,.095f),bronze);
            Box(new(0,32.85f,.95f),new(1.28f,.14f,.82f),wood,true);
            for (int a=-1; a<=1; a+=2)
            for (int b=-1; b<=1; b+=2)
                Box(new(a*.53f,32.39f,.95f+b*.33f),new(.07f,.79f,.07f),steel);
            Box(new(0,32.914f,.95f),new(.90f,.010f,.70f),equipmentMat);
            for (int side=-1;side<=1;side+=2)
            {
                // Inlaid start guides and equipment pads sit flush with the existing roof and table
                for(int n=0;n<10;n++)
                    Box(new(side*.90f,32.012f,2.45f+n*.95f),new(.042f,.016f,.47f),landingLight);
                Box(new(side*.56f,32.850f,.538f),new(.013f,.04f,.008f),landingLight);
                Box(new(side*3.04f,32.055f,12.27f),new(.26f,.10f,.26f),darkTrim);
                Box(new(side*3.04f,32.115f,12.27f),new(.20f,.042f,.20f),amber);
            }
        }

        public void Build()
        {
            root.gameObject.layer = AnchorLayer;
            Streets();
            for (int ix=-4; ix<=4; ix++)
            for (int iz=-5; iz<=5; iz++)
            {
                batch = blocks[(ix < -1 ? 0 : ix > 1 ? 2 : 1) + 3 * (iz < -1 ? 0 : iz > 1 ? 2 : 1)];
                float x=ix*49f, z=iz*47f;
                bool near=Mathf.Abs(ix)<=2 && Mathf.Abs(iz)<=3;
                if (ix==0 && iz==0) { LaunchRoof(); continue; }
                if (ix==0 && iz==1) { Tower(x,z,28,34,62,2,true); continue; }
                if (ix==-1 && iz==2) { Landmark(x,z,28,23,79,true); continue; }
                if (ix==2 && iz==2) { Landmark(x,z,31,26,92,false); continue; }
                if (ix==2 && (iz==0||iz==1)) { Park(x,z); continue; }
                float h=R(18,65)+ (Mathf.Abs(x)<100 && z>40 ? R(0,20) : 0);
                if (Mathf.Abs(ix)==1 && iz==0) h=R(47,58);
                Tower(x+R(-2.2f,2.2f),z+R(-1.7f,1.7f),R(22,31),R(21,31),h,random.Next(6),near);
            }
            Waterfront();
            for (int i=0;i<blocks.Length;i++)
            {
                var chunk=new GameObject("District sector "+(i+1)).transform;
                chunk.SetParent(root,false);
                foreach(var pair in blocks[i]) pair.Value.Flush(chunk,pair.Key);
            }
        }
    }

    public static void Build()
    {
        if (GameObject.Find("Manhattan | city blocks")) return;
        new District().Build();
        SkylineCityRoute.Build(GameObject.Find("Manhattan | city blocks"));
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.53f,.62f,.80f);
        RenderSettings.ambientEquatorColor = new Color(.43f,.40f,.48f);
        RenderSettings.ambientGroundColor = new Color(.28f,.30f,.39f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 77;
        RenderSettings.fogEndDistance = 361;
        RenderSettings.fogColor = new Color(.32f,.37f,.50f);
        var sky=Resources.Load<Shader>("SkylineCitySky");
        if (sky) RenderSettings.skybox=new Material(sky);
        var sun=new GameObject("Evening sun");
        sun.transform.rotation=Quaternion.Euler(30,-43,0);
        var lamp=sun.AddComponent<Light>();
        lamp.type=LightType.Directional;
        lamp.color=new Color(.97f,.84f,.72f);
        lamp.intensity=1.09f;
        lamp.shadows=LightShadows.None;
    }
}
