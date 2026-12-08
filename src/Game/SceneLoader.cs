using System.Numerics;
using System.Text.Json;
using Engine.ECS;
using Engine.Assets;
using Engine.Graphics;
using Silk.NET.OpenGL;
using Engine.Scene;

namespace Game;

public sealed class SceneFile 
{ 
    public PlayerDef Player { get; set; } = null!; 
    public List<MobDef> Mobs { get; set; } = new(); 
    public List<PropDef> Props { get; set; } = new(); 
}
public sealed class PlayerDef 
{ 
    public string Model { get; set; } = ""; 
    public float[] Pos { get; set; } = new float[3]; 
    public float Scale { get; set; } = 1; 
    public float Hp { get; set; } = 100; 
}
public sealed class MobDef 
{ 
    public string Model { get; set; } = ""; 
    public float[] Pos { get; set; } = new float[3]; 
    public float Scale { get; set; } = 0.01f; 
    public float Hp { get; set; } = 60; 
    public int Pack { get; set; } 
    public float Aggro { get; set; } = 9;
    public float Knockback { get; set; } = 0f;
    public float Radius { get; set; } = 0.6f;
    public float AttackCd { get; set; } = 1f;
    public string AttackClip { get; set; } = "unarmedattack01";
}
public sealed class PropDef
{
    public float[] Pos { get; set; } = new float[3];
    public float Radius { get; set; } = 0.7f;
    public float Height { get; set; } = 1;
    public string Kind { get; set; } = "rock";   // rock | stump | bush | crate
    public string Model { get; set; } = "";      // glTF перекрывает Kind; Radius задаёшь вручную
    public float Scale { get; set; } = 1f;
    public float Yaw { get; set; } = 0f;         // градусы
    public int Seed { get; set; }                // 0 → детерминированно из позиции
}

public static class SceneLoader
{
    private static Vector3 V(float[] a) => new(a[0], a[1], a[2]);

    public static int Load(World w, GL gl, string path,
        Dictionary<string, GltfModel> cache, AbilityDef[] defs, Heightfield height)
    {
        var s = JsonSerializer.Deserialize<SceneFile>(File.ReadAllText(AssetPath.Resolve(path)),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        var crate = MakeCube(gl);
        int player = SpawnPlayer(w, gl, s.Player, cache, defs);
        foreach (var m in s.Mobs) SpawnMob(w, gl, m, cache);
        foreach (var p in s.Props) SpawnProp(w, gl, p, crate, cache, height);
        return player;
    }

    private static GltfModel Model(GL gl, Dictionary<string, GltfModel> c, string path)
    {
        if (!c.TryGetValue(path, out var m)) { m = GltfLoader.Load(gl, path); c[path] = m; }
        return m;
    }

    private static int SpawnPlayer(World w, GL gl, PlayerDef d,
        Dictionary<string, GltfModel> c, AbilityDef[] defs)
    {
        int e = w.Create();
        w.Add<Transform>(e) = new Transform { Pos = V(d.Pos) };
        w.Add<Movement>(e) = new Movement { Speed = 3f };
        w.Add<Collider>(e) = new Collider { Radius = 0.35f };
        w.Add<Health>(e) = new Health { Hp = d.Hp, Max = d.Hp };
        w.Add<Combat>(e) = new Combat
            { Damage = 25, Range = 1.8f, Knockback = 6f, AttackCd = 0.45f, AttackClip = "slash01" };
        w.Add<Velocity>(e);
        w.Add<AttackTarget>(e);
        w.Add<Abilities>(e) = new Abilities
        {
            A0 = new AbilityState { Charges = 1, Max = 1, Cd = defs[0].Cd },
            A1 = new AbilityState { Charges = 1, Max = 1, Cd = defs[1].Cd },
            A2 = new AbilityState { Charges = 1, Max = 1, Cd = defs[2].Cd },
        };
        w.Add<Renderable>(e) = new Renderable { Model = Model(gl, c, d.Model), Scale = d.Scale, Tint = Vector3.One, AnimIndex = 0 };
        w.Add<PlayerTag>(e);
        var model = Model(gl, c, d.Model);
        w.Add<Renderable>(e) = new Renderable { Model = model, Scale = d.Scale, Tint = Vector3.One, AnimIndex = 0 };
        w.Add<AnimState>(e) = new AnimState { Clip = model.Anims.TryGetValue("idle01", out var idle) ? idle : 0, Loop = true };
        w.Add<PendingAction>(e) = new PendingAction { Fired = true };
        w.Add<PlayerTag>(e);
        return e;
    }

    private static void SpawnMob(World w, GL gl, MobDef d, Dictionary<string, GltfModel> c)
    {
        var model = Model(gl, c, d.Model);

        int e = w.Create();
        w.Add<Transform>(e) = new Transform { Pos = V(d.Pos) };
        w.Add<ObstacleTag>(e);
        w.Add<Health>(e) = new Health { Hp = d.Hp, Max = d.Hp };
        w.Add<Collider>(e) = new Collider { Radius = d.Radius };
        w.Add<Combat>(e) = new Combat
            { Damage = 8, Range = 1.2f, Knockback = d.Knockback, AttackCd = d.AttackCd, AttackClip = d.AttackClip };
        w.Add<AI>(e) = new AI { Aggro = d.Aggro };
        w.Add<Movement>(e) = new Movement { Speed = 2.5f };
        w.Add<Velocity>(e);
        w.Add<MobTag>(e);
        if (d.Pack != 0) w.Add<Pack>(e) = new Pack { Id = d.Pack };
        w.Add<Renderable>(e) = new Renderable { Model = model, Scale = d.Scale, Tint = Vector3.One, AnimIndex = 2 };

        if (model.Anims.ContainsKey("idle01") && model.Anims.ContainsKey("run01"))
        {
            w.Add<AnimState>(e) = new AnimState { Clip = model.Anims["idle01"], Loop = true };
            w.Add<PendingAction>(e) = new PendingAction { Fired = true };
        }
    }

    private static void SpawnProp(World w, GL gl, PropDef d, Mesh crate,
                                  Dictionary<string, GltfModel> cache, Heightfield height)
    {
        int e = w.Create();
        float x = d.Pos[0], z = d.Pos[2];
        w.Add<Transform>(e) = new Transform
        {
            Pos = new Vector3(x, height.Sample(x, z), z),   // реквизит всегда стоит на земле
            Yaw = d.Yaw * MathF.PI / 180f
        };
        w.Add<Collider>(e) = new Collider { Radius = d.Radius };
        w.Add<ObstacleTag>(e);

        if (!string.IsNullOrWhiteSpace(d.Model))
        {
            w.Add<Renderable>(e) = new Renderable
            { Model = Model(gl, cache, d.Model), Scale = d.Scale, Tint = Vector3.One };
            return;
        }

        int seed = d.Seed != 0 ? d.Seed : (int)(x * 733f + z * 977f) & 0x7FFF;
        w.Add<Renderable>(e) = new Renderable
        {
            Mesh = PropFactory.Create(gl, d.Kind, d.Radius, d.Height, seed, crate),
            Size = Vector3.One,          // габарит уже запечён в геометрию под коллайдер
            Tint = Vector3.One
        };
    }

    private static Mesh MakeCube(GL gl)
    {
        var v = new List<Vertex>(); var idx = new List<ushort>();
        void Face(Vector3 n, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int s = v.Count;
            v.Add(new Vertex { Position = a, Normal = n, Color = Vector3.One, UV = new(0, 0) });
            v.Add(new Vertex { Position = b, Normal = n, Color = Vector3.One, UV = new(1, 0) });
            v.Add(new Vertex { Position = c, Normal = n, Color = Vector3.One, UV = new(1, 1) });
            v.Add(new Vertex { Position = d, Normal = n, Color = Vector3.One, UV = new(0, 1) });
            idx.AddRange(new ushort[] { (ushort)s, (ushort)(s+1), (ushort)(s+2), (ushort)(s+2), (ushort)(s+3), (ushort)s });
        }
        float h = 0.5f;
        Face(Vector3.UnitY,  new(-h,h,h),  new(h,h,h),  new(h,h,-h), new(-h,h,-h));
        Face(-Vector3.UnitY, new(-h,-h,-h),new(h,-h,-h),new(h,-h,h), new(-h,-h,h));
        Face(Vector3.UnitX,  new(h,-h,h),  new(h,-h,-h),new(h,h,-h), new(h,h,h));
        Face(-Vector3.UnitX, new(-h,-h,-h),new(-h,-h,h),new(-h,h,h), new(-h,h,-h));
        Face(Vector3.UnitZ,  new(-h,-h,h), new(h,-h,h), new(h,h,h),  new(-h,h,h));
        Face(-Vector3.UnitZ, new(h,-h,-h), new(-h,-h,-h),new(-h,h,-h),new(h,h,-h));
        return new Mesh(gl, v.ToArray(), idx.ToArray());
    }
}