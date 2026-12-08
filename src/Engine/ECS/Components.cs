using System.Numerics;
using Engine.Assets;
using Engine.Graphics;

namespace Engine.ECS;

public struct Transform { public Vector3 Pos; public float Yaw; }
public struct Velocity { public Vector3 Vel; }
public struct Movement { public Vector3 Target; public float Speed; public bool Moving; public float Walk; }
public struct Collider { public float Radius; }
public struct Health { public float Hp, Max; public bool Dead; public float Respawn; }
public struct Renderable
{
    public GltfModel? Model;      // персонажи и glTF-реквизит
    public Mesh? Mesh;            // процедурный реквизит, квады, ящики
    public Texture2D? Texture;    // для Mesh-ветки: null → без текстуры, только vertex color
    public float Scale;
    public Vector3 Size;
    public Vector3 Tint;
    public int AnimIndex;
}
public struct PlayerTag { }
public struct MobTag { }
public struct ObstacleTag { }
public struct Combat
{
    public float Cd, Flash, Damage, Range, Knockback;
    public float AttackCd;      // минимальный темп атак
    public string AttackClip;   // клип замаха
}
public struct AI { public float Aggro; public bool Angry; }
public struct NumberTag { }
public struct AttackTarget { public int Entity; public bool Active; }
public struct AbilityState { public int Charges, Max; public float Regen, Cd; }
public struct Abilities { public AbilityState A0, A1, A2; }
public struct Projectile { public float Damage, Radius, Life, Knockback; }
public struct Effect { public float T, Dur, Radius; }   // расширяющееся кольцо новы
public struct Pack { public int Id; }
public struct AnimState
{
    public int Clip;    // индекс клипа в glTF
    public float Time;  // секунды от начала клипа
    public bool Loop;
    public float Lock;  // остаток времени непрерываемого клипа (атака/смерть)
}
public struct Number { public float Val, T; public Vector3 Color; }
public struct PendingAction
{
    public int Kind;        // 0 melee, 1 bolt, 2 nova, 3 heal
    public float At;        // доля клипа, на которой срабатывает эффект
    public float Damage, Range;
    public Vector3 Dir;     // направление снаряда, фиксируется в момент нажатия
    public bool Fired;
}