using System.Numerics;
using Engine.Diagnostics;
using Engine.Graphics;
using Engine.Platform;
using Engine.Scene;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Engine.Assets;
using Engine.ECS;

namespace Game;

internal partial class MyGame : EngineHost
{
    private ShaderProgram _shader = null!;
    private Mesh _quad = null!;
    private Texture2D _tile = null!;
    private IsoCamera _camera = null!;
    private ImGuiLayer _imgui = null!;
    private IKeyboard _kb = null!;
    private IMouse _mouse = null!;
    private Vector3 _clearColor = new(0.07f, 0.08f, 0.10f);
    private bool _wireframe, _cull = true, _depth = true;
    private TexFilter _filter = TexFilter.Trilinear;
    private int _grid = 32;
    private int _drawCalls;
    private const float Tile = 2f;
    private GpuProfiler _gpuWorld = null!, _gpuUi = null!;
    private double _cpuMs, _cpuMsAvg;
    private float _lightAzimuth = 140f;
    private Vector3 _lightDir = Vector3.Normalize(new Vector3(-0.4f, 1.2f, 0.3f));
    private bool _debugNormals;
    private float _animTime;
    private bool _play = true;
    private bool _follow = true;
    private float _yawOffset;
    private Heightfield _height = null!;
    private float _maxStep = 0.45f, _playerRadius = 0.35f;
    private bool _showColliders = true;
    private bool _lmbHeld;
    private World _world = new();
    private int _player;
    private Mesh _ring = null!;
    private Mesh _wall = null!;
    private const float Step = 0.4f;
    private bool _lmbEdge = false;
    private int _selectedAbility, _maxCharges = 1;
    private bool _rmbEdge;
    private readonly Dictionary<string, GltfModel> _modelCache = new();
    private int _kills;
    private bool _shiftHeld;
    private static readonly AbilityDef[] _defs =
    {
        new("Bolt", 2f, 12f, "cast02", true,  40f),
        new("Nova", 5f,  4f, "cast02", false, 30f),
        new("Heal", 6f,  0f, "cast01", false, 40f),
    };
    private float _animRate = 1.25f;   // темп анимаций; Lock/Cd делятся на него

    // Время контакта по клипам — крутится здесь, независимо от _animRate
    private static readonly Dictionary<string, float> _hitAt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["slash01"] = 0.35f,
        ["cast02"] = 0.45f,
        ["cast01"] = 0.50f,
    };
    private float HitAtFor(string clip) =>
        Math.Clamp(_hitAt.TryGetValue(clip, out var v) ? v : 0.4f, 0f, 0.95f);

    protected override void OnLoad()
    {
        _kb = Input.Keyboards[0];
        _mouse = Input.Mice[0];
        _kb.KeyDown += (_, key, _) => { if (key == Key.Escape) Exit(); };
        _mouse.Scroll += (_, wheel) =>
        {
            if (_imgui.WantMouse) return;
            _camera.ZoomAt(MouseScreen, MathF.Pow(1.15f, -wheel.Y));
        };

        _gpuWorld = new GpuProfiler(Gl);
        _gpuUi = new GpuProfiler(Gl);

        _camera = new IsoCamera(FramebufferSize);
        _imgui = new ImGuiLayer(Gl, Input);
        _shader = new ShaderProgram(Gl, "assets/shaders/basic.vert", "assets/shaders/basic.frag");
        _tile = TextureLoader.Exists("assets/textures/ground.png")
                ? TextureLoader.LoadRgba(Gl, "assets/textures/ground.png")
                : Texture2D.FromRgba(Gl, 256, 256, GroundTexture.Make(256));
        _ring = MakeRing(Gl);

        _height = new Heightfield(_grid, Tile, Terrace);

        // Квад лежит в XZ, нормаль +Y (см. вычисление winding выше)
        Vertex[] vertices =
        [
            new() { Position = new(-0.5f, 0f,  0.5f), Color = Vector3.UnitY, UV = new(0f, 0f) },
            new() { Position = new( 0.5f, 0f,  0.5f), Color = Vector3.UnitY, UV = new(1f, 0f) },
            new() { Position = new( 0.5f, 0f, -0.5f), Color = Vector3.UnitY, UV = new(1f, 1f) },
            new() { Position = new(-0.5f, 0f, -0.5f), Color = Vector3.UnitY, UV = new(0f, 1f) },
        ];
        ushort[] indices = [0, 1, 2, 2, 3, 0];
        _quad = new Mesh(Gl, vertices, indices);
        // Вертикальная юбка террасы: X — ширина тайла, Y — высота уступа.
        // UV по вертикали = Step/Tile, чтобы тексель совпадал с полом.
        _wall = new Mesh(Gl, new[]
        {
            new Vertex { Position = new Vector3(-0.5f, 0f, 0f), Normal = Vector3.UnitZ, Color = Vector3.One, UV = new Vector2(0f, 0f) },
            new Vertex { Position = new Vector3( 0.5f, 0f, 0f), Normal = Vector3.UnitZ, Color = Vector3.One, UV = new Vector2(1f, 0f) },
            new Vertex { Position = new Vector3( 0.5f, 1f, 0f), Normal = Vector3.UnitZ, Color = Vector3.One, UV = new Vector2(1f, Step / Tile) },
            new Vertex { Position = new Vector3(-0.5f, 1f, 0f), Normal = Vector3.UnitZ, Color = Vector3.One, UV = new Vector2(0f, Step / Tile) },
        }, new ushort[] { 0, 1, 2, 2, 3, 0 });

        _kb.KeyDown += (_, k, _) =>
        {
            if (k == Key.Number1) _selectedAbility = 0;
            if (k == Key.Number2) _selectedAbility = 1;
            if (k == Key.Number3) _selectedAbility = 2;
        };

        _mouse.MouseDown += (_, b) =>
        {
            if (b == MouseButton.Left) { _lmbHeld = true; _lmbEdge = true; }
            if (b == MouseButton.Right) _rmbEdge = true;
        };
        _mouse.MouseUp += (_, b) =>
        {
            if (b == MouseButton.Left) { _lmbHeld = false; _world.Get<AttackTarget>(_player).Active = false; }
        };
        _kb.KeyDown += (_, k, _) => { if (k is Key.ShiftLeft or Key.ShiftRight) _shiftHeld = true; };
        _kb.KeyUp += (_, k, _) => { if (k is Key.ShiftLeft or Key.ShiftRight) _shiftHeld = false; };

        _player = SceneLoader.Load(_world, Gl, "assets/scene.json", _modelCache, _defs, _height);
    }

    private Vector2 MouseScreen => new(_mouse.Position.X, _mouse.Position.Y);

    protected override void OnUpdate(double dt)
    {
        if (_imgui.WantKeyboard) return;
        float f = (float)dt;

        var move = Vector3.Zero;
        if (_kb.IsKeyPressed(Key.W)) { move += _camera.Forward; _follow = false; }
        if (_kb.IsKeyPressed(Key.S)) { move -= _camera.Forward; _follow = false; }
        if (_kb.IsKeyPressed(Key.D)) { move += _camera.Right; _follow = false; }
        if (_kb.IsKeyPressed(Key.A)) { move -= _camera.Right; _follow = false; }
        if (move != Vector3.Zero)
            _camera.Target += Vector3.Normalize(move) * (_camera.ViewHeight * 0.8f) * f;

        if (_kb.IsKeyPressed(Key.Q)) _camera.Yaw -= 1.2f * f;
        if (_kb.IsKeyPressed(Key.E)) _camera.Yaw += 1.2f * f;
        if (_play) _animTime += (float)dt;

        InputSystem();
        AutoAttackSystem();
        CastSystem();
        AISystem();
        AnimSystem((float)dt);
        ActionSystem();
        MovementSystem((float)dt);
        SeparationSystem();
        ProjectileSystem((float)dt);
        EffectSystem((float)dt);
        CooldownSystem((float)dt);
        NumberSystem((float)dt);
        CameraSystem((float)dt);
    }

    protected override void OnResize(Vector2D<int> size) => _camera?.SetViewport(size);

    protected override void OnRender(double dt)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();

        Gl.ClearColor(_clearColor.X, _clearColor.Y, _clearColor.Z, 1f);
        Gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        // Объявляем своё состояние каждый кадр — ImGui оставил контекст в своём виде
        if (_depth) Gl.Enable(EnableCap.DepthTest); else Gl.Disable(EnableCap.DepthTest);
        Gl.DepthFunc(DepthFunction.Less);
        if (_cull) Gl.Enable(EnableCap.CullFace); else Gl.Disable(EnableCap.CullFace);
        Gl.CullFace(TriangleFace.Back);
        Gl.FrontFace(FrontFaceDirection.Ccw);
        Gl.PolygonMode(TriangleFace.FrontAndBack, _wireframe ? PolygonMode.Line : PolygonMode.Fill);

        _gpuWorld.Begin();
        _tile.SetFilter(_filter);
        _tile.Bind(TextureUnit.Texture0);
        _shader.Use();

        _tile.SetFilter(_filter);
        _tile.Bind(TextureUnit.Texture0);

        _shader.Use();
        _shader.SetUniform("uDebugNormals", _debugNormals ? 1 : 0);
        _shader.SetUniform("uTexture", 0);
        _shader.SetUniform("uUvScale", 1f);
        _shader.SetUniform("uLightDir", _lightDir);
        _shader.SetUniform("uViewProjection", _camera.ViewProjection);

        _shader.SetUniform("uUseTexture", 1);
        _shader.SetUniform("uSkinned", 0);

        _drawCalls = 0;
        float half = (_grid - 1) / 2f;
        Gl.Disable(EnableCap.CullFace);
        for (int z = 0; z < _grid; z++)
            for (int x = 0; x < _grid; x++)
            {
                float wx = (x - half) * Tile, wz = (z - half) * Tile, y = Terrace(x, z);
                DrawWalls(x, z, wx, wz, y);
                DrawTile(wx, y, wz, TileTint(x, z, y));
            }
        
        if (_cull) Gl.Enable(EnableCap.CullFace);

        _camera.ScreenRay(MouseScreen, out var ro, out var rd);
        Vector3 hit = _height.Raycast(ro, rd, 400f, out var hh) ? hh : _camera.ScreenToGround(MouseScreen);

        int hx = (int)MathF.Round(hit.X / Tile + half);
        int hz = (int)MathF.Round(hit.Z / Tile + half);
        if (hx >= 0 && hx < _grid && hz >= 0 && hz < _grid)
            DrawTile((hx - half) * Tile, Terrace(hx, hz) + 0.01f, (hz - half) * Tile,
                     new Vector3(1.6f, 1.3f, 0.6f));

        var at = _world.Get<AttackTarget>(_player);
        if (at.Active && !_world.Get<Health>(at.Entity).Dead)
            DrawFloorRing(_world.Get<Transform>(at.Entity).Pos, _world.Get<Collider>(at.Entity).Radius * 2.4f, 1f, new Vector3(1, 1, 1));

        Gl.Disable(EnableCap.CullFace);

        foreach (int e in _world.Set<MobTag>().Entities())
        {
            var h = _world.Get<Health>(e); if (h.Dead) continue;
            float f = Math.Clamp(h.Hp / h.Max, 0, 1);
            DrawFloorRing(_world.Get<Transform>(e).Pos, _world.Get<Collider>(e).Radius * 2, f, HpColor(f));
        }

        if (_showColliders)
        {
            foreach (int e in _world.Set<ObstacleTag>().Entities())
            {
                if (_world.Has<MobTag>(e)) continue;
                DrawFloorRing(_world.Get<Transform>(e).Pos, _world.Get<Collider>(e).Radius, 1f,
                              new Vector3(0.30f, 0.34f, 0.40f));
            }
        }

        foreach (int e in _world.Set<Effect>().Entities())
        {
            var f = _world.Get<Effect>(e);
            float r = f.Radius * (f.T / f.Dur);
            DrawFloorRing(_world.Get<Transform>(e).Pos, r, 1f, new Vector3(0.3f, 0.6f, 1f));
        }

        _shader.SetUniform("uSkinned", 0);
        _shader.SetUniform("uUseTexture", 1);
        _tile.Bind(TextureUnit.Texture0);

        if (_cull) Gl.Enable(EnableCap.CullFace);

        _shader.SetUniform("uUseTexture", 0);

        RenderSystem();
        _shader.SetUniform("uSkinned", 0);

        _gpuWorld.End();

        _gpuUi.Begin();
        _gpuUi.End();

        _cpuMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        _cpuMsAvg += (_cpuMs - _cpuMsAvg) * (1.0 - Math.Exp(-10.0 * dt));   // dt-независимое сглаживание

        DrawDebugUi(dt, hit);
    }

    private void DrawTile(float x, float y, float z, Vector3 tint)
    {
        _shader.SetUniform("uModel",
            Matrix4x4.CreateScale(Tile, 1f, Tile) * Matrix4x4.CreateTranslation(x, y, z));
        _shader.SetUniform("uTint", tint);
        _quad.Draw();
        _drawCalls++;
    }

    /// Ступенчатая пирамида в центре — чтобы было видно работу depth buffer.
    private float Terrace(int x, int z)
    {
        int d = Math.Max(Math.Abs(x - _grid / 2), Math.Abs(z - _grid / 2));
        return Math.Max(0, 3 - d) * Step;
    }

    private static Vector3 TileTint(int x, int z, float y)
    {
        float h = Hash01(x, z);
        float v = (0.94f + 0.12f * h) * (1f + y * 0.10f);
        return new Vector3(v, v * 1.01f, v * 1.04f);
    }

    private static float Hash01(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
        }
    }

    private void DrawWalls(int x, int z, float wx, float wz, float y)
    {
        TryWall(x + 1, z, wx + Tile * 0.5f, wz, y, MathF.PI * 0.5f);
        TryWall(x - 1, z, wx - Tile * 0.5f, wz, y, -MathF.PI * 0.5f);
        TryWall(x, z + 1, wx, wz + Tile * 0.5f, y, 0f);
        TryWall(x, z - 1, wx, wz - Tile * 0.5f, y, MathF.PI);
    }

    private void TryWall(int nx, int nz, float ex, float ez, float y, float rot)
    {
        // за краем карты — обрыв вниз, чтобы мир не выглядел парящей плиткой
        float ny = (nx < 0 || nz < 0 || nx >= _grid || nz >= _grid) ? -0.6f : Terrace(nx, nz);
        float diff = y - ny;
        if (diff <= 0.001f) return;

        _shader.SetUniform("uModel",
            Matrix4x4.CreateScale(Tile, diff, 1f) * Matrix4x4.CreateRotationY(rot) * Matrix4x4.CreateTranslation(ex, ny, ez));
        _shader.SetUniform("uTint", new Vector3(0.62f, 0.64f, 0.70f));
        _wall.Draw();
        _drawCalls++;
    }

    private static byte[] MakeTileRgba(int size)
    {
        var data = new byte[size * size * 4];
        var rng = new Random(12345);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                bool border = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                float v = (border ? 0.18f : 0.42f) + (float)rng.NextDouble() * 0.06f
                        + ((x + y) % 8 == 0 ? 0.04f : 0f);
                data[i + 0] = (byte)(Math.Clamp(v * 0.95f, 0f, 1f) * 255f);
                data[i + 1] = (byte)(Math.Clamp(v * 1.00f, 0f, 1f) * 255f);
                data[i + 2] = (byte)(Math.Clamp(v * 1.10f, 0f, 1f) * 255f);
                data[i + 3] = 255;
            }
        return data;
    }

    protected override void OnShutdown()
    {
        _imgui.Dispose(); _tile.Dispose(); _quad.Dispose(); _shader.Dispose(); 
        _gpuWorld.Dispose(); _gpuUi.Dispose(); _ring.Dispose(); _wall.Dispose();
        PropFactory.DisposeAll();
    }

    private int PickMob(Vector3 o, Vector3 d)
    {
        int best = -1; float bestT = float.MaxValue;
        foreach (int m in _world.Set<MobTag>().Entities())
        {
            if (_world.Get<Health>(m).Dead) continue;
            var c = _world.Get<Transform>(m).Pos + Vector3.UnitY * 0.5f;
            float r = _world.Get<Collider>(m).Radius * 1.5f;
            float t = Vector3.Dot(c - o, d); if (t < 0) continue;
            if (((o + d * t) - c).Length() < r && t < bestT) { bestT = t; best = m; }
        }
        return best;
    }

    private static ref AbilityState AbilityRef(ref Abilities ab, int i)
    {
        if (i == 0) return ref ab.A0;
        if (i == 1) return ref ab.A1;
        return ref ab.A2;
    }

}

internal static class Program
{
    private static void Main() => new MyGame().Run("Iso RPG — isometric camera", 1920, 1080);
}