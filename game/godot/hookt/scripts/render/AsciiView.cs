#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Hookt.Render;

/// <summary>
/// Committed ASCII renderer host + Cinder Vigil character & translucent occlusion passes:
/// - ColorView + IdView (grid-snapped) -> ascii_grid.gdshader (world-locked 8x16 ASCII world).
/// - FxView (smooth full-res) -> grass blades, water streamlines, sparks, splashes, fishing line.
/// - CharView (smooth full-res) -> char_ascii_2d.gdshader (Cinder Vigil micro-ASCII 4x7 character
///   with dark ink cell backing, woven straw hat ribs, and pleated robe shading).
/// - FadeColorView + FadeIdView (active ONLY while a prop occludes the player) -> translucent
///   ascii_grid.gdshader composited smoothly at alpha 1.0 -> 0.37 right OVER the crisp character,
///   matching Cinder Vigil's unmistakable translucent foreground prop look.
/// Keys: +/- glyph size, F1 cycle debug view, F3 perf overlay.
/// </summary>
public partial class AsciiView : Control
{
    [Export] public PackedScene World = null!;
    [Export] public int CellWidth = 8;
    [Export] public int CellHeight = 16;
    [Export] public int SupersampleX = 2;
    [Export] public float CameraSize = 18f;

    private SubViewport _colorVp = null!, _idVp = null!, _fxVp = null!, _charVp = null!;
    private SubViewport _fadeColorVp = null!, _fadeIdVp = null!;
    private Camera3D _colorCam = null!, _idCam = null!, _fxCam = null!, _charCam = null!;
    private Camera3D _fadeColorCam = null!, _fadeIdCam = null!;
    private ShaderMaterial _material = null!;
    private ShaderMaterial _charMaterial = null!;
    private ShaderMaterial _fadeMaterial = null!;
    private ShaderMaterial _postMaterial = null!;
    private TextureRect _fadeDisplay = null!;
    private Node3D? _worldNode;
    private IsoCamera? _iso;
    private World.WorldLighting? _lighting;
    private Vector2I _viewCells, _totalCells;
    private int _debugView;
    private float _outlineStrength = 0.6f;
    private float _bloomStrength = 0.45f;
    private float _vignetteStrength = 0.55f;
    private readonly Dictionary<ulong, float> _activeFaders = new();

    public Vector2I ViewCells => _viewCells;
    public bool ShowPerfOverlay { get; set; }

    public float OutlineStrength
    {
        get => _outlineStrength;
        set
        {
            _outlineStrength = Mathf.Clamp(value, 0f, 1.2f);
            _material?.SetShaderParameter("outline_strength", _outlineStrength);
            _fadeMaterial?.SetShaderParameter("outline_strength", _outlineStrength);
        }
    }

    public float BloomStrength
    {
        get => _bloomStrength;
        set
        {
            _bloomStrength = Mathf.Clamp(value, 0f, 1.0f);
            _postMaterial?.SetShaderParameter("bloom_strength", _bloomStrength);
        }
    }

    public float VignetteStrength
    {
        get => _vignetteStrength;
        set
        {
            _vignetteStrength = Mathf.Clamp(value, 0f, 1.0f);
            _postMaterial?.SetShaderParameter("vignette_strength", _vignetteStrength);
        }
    }

    public void SetCellWidth(int width)
    {
        CellWidth = Mathf.Clamp(width, 4, 20);
        CellHeight = CellWidth * 2;
        if (_colorVp != null) UpdateGrid();
    }

    /// <summary>Called by occluding MapProps to smoothly drive the translucent foreground ASCII pass.</summary>
    public void ReportPropFade(ulong instanceId, float opacity, bool active)
    {
        if (active)
            _activeFaders[instanceId] = opacity;
        else
            _activeFaders.Remove(instanceId);

        UpdateFadeOverlayState();
    }

    private void UpdateFadeOverlayState()
    {
        if (_fadeDisplay == null) return;
        if (_activeFaders.Count == 0)
        {
            _fadeDisplay.Visible = false;
            _fadeColorVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            _fadeIdVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            return;
        }

        float minOpacity = 1.0f;
        foreach (float op in _activeFaders.Values)
            if (op < minOpacity) minOpacity = op;

        _fadeDisplay.Visible = true;
        _fadeColorVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        _fadeIdVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        _fadeMaterial.SetShaderParameter("global_alpha", minOpacity);
    }

    public override void _Ready()
    {
        AddToGroup("ascii_view");
        ProcessPriority = 100; // after gameplay moved the IsoCamera
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _colorVp = MakeViewport("ColorView");
        _idVp = MakeViewport("IdView");
        _fxVp = MakeViewport("FxView", transparent: true);
        _charVp = MakeViewport("CharView", transparent: true);
        _fadeColorVp = MakeViewport("FadeColorView");
        _fadeIdVp = MakeViewport("FadeIdView");
        _fadeColorVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        _fadeIdVp.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;

        AddChild(_colorVp);
        AddChild(_idVp);
        AddChild(_fxVp);
        AddChild(_charVp);
        AddChild(_fadeColorVp);
        AddChild(_fadeIdVp);

        // Host the 3D world directly under the root viewport; skip instantiating if a world
        // Node3D was already placed directly as a child in main.tscn.
        foreach (Node child in GetChildren())
            if (child is Node3D n3) { _worldNode = n3; break; }

        if (_worldNode == null && World != null)
        {
            _worldNode = World.Instantiate<Node3D>();
            AddChild(_worldNode);
        }

        var idEnv = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        var clearEnv = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };

        _colorCam = MakeCamera(GlyphTag.WorldLayer, null);
        _colorVp.AddChild(_colorCam);
        _idCam = MakeCamera(GlyphTag.IdLayer, idEnv);
        _idVp.AddChild(_idCam);
        _fxCam = MakeCamera(GlyphTag.FxLayer, clearEnv);
        _fxVp.AddChild(_fxCam);
        _charCam = MakeCamera(GlyphTag.CharLayer, clearEnv);
        _charVp.AddChild(_charCam);
        _fadeColorCam = MakeCamera(GlyphTag.FadeWorldLayer, null);
        _fadeColorVp.AddChild(_fadeColorCam);
        _fadeIdCam = MakeCamera(GlyphTag.FadeIdLayer, idEnv);
        _fadeIdVp.AddChild(_fadeIdCam);

        _colorCam.Current = true;
        _idCam.Current = true;
        _fxCam.Current = true;
        _charCam.Current = true;
        _fadeColorCam.Current = true;
        _fadeIdCam.Current = true;

        var gridShader = GD.Load<Shader>("res://render/shaders/ascii_grid.gdshader");
        var atlas = GD.Load<Texture2D>("res://render/glyph_atlas.png");

        // Layer 1: World-locked 8x16 ASCII world pass.
        _material = new ShaderMaterial { Shader = gridShader };
        _material.SetShaderParameter("atlas", atlas);
        _material.SetShaderParameter("id_tex", _idVp.GetTexture());
        _material.SetShaderParameter("outline_strength", _outlineStrength);
        LoadRamps(_material);

        var display = new TextureRect
        {
            Name = "WorldDisplay",
            Texture = _colorVp.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            Material = _material,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        display.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(display);

        // Layer 2: Smooth full-res free-glyph FX (grass, water streamlines, sparks, splashes, line).
        var fxDisplay = new TextureRect
        {
            Name = "FxDisplay",
            Texture = _fxVp.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        fxDisplay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(fxDisplay);

        // Layer 3: Cinder Vigil micro-ASCII (4x7 px) hero character & fishing rod pass.
        _charMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/char_ascii_2d.gdshader") };
        _charMaterial.SetShaderParameter("atlas", atlas);
        var charDisplay = new TextureRect
        {
            Name = "CharDisplay",
            Texture = _charVp.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            Material = _charMaterial,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        charDisplay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(charDisplay);

        // Layer 4: Translucent foreground ASCII props (smooth alpha 1.0 -> 0.37 over the character).
        _fadeMaterial = new ShaderMaterial { Shader = gridShader };
        _fadeMaterial.SetShaderParameter("atlas", atlas);
        _fadeMaterial.SetShaderParameter("id_tex", _fadeIdVp.GetTexture());
        _fadeMaterial.SetShaderParameter("outline_strength", _outlineStrength);
        _fadeMaterial.SetShaderParameter("transparent_bg", true);
        _fadeMaterial.SetShaderParameter("global_alpha", 1.0f);
        LoadRamps(_fadeMaterial);

        _fadeDisplay = new TextureRect
        {
            Name = "FadeDisplay",
            Texture = _fadeColorVp.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            Material = _fadeMaterial,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _fadeDisplay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_fadeDisplay);

        // Layer 5: Selective soft bloom + radial vignette.
        _postMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/post_process.gdshader") };
        _postMaterial.SetShaderParameter("bloom_strength", _bloomStrength);
        _postMaterial.SetShaderParameter("vignette_strength", _vignetteStrength);
        var post = new ColorRect
        {
            Name = "PostProcess",
            Material = _postMaterial,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        post.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(post);

        // Layer 6: Crisp monospace UI layers.
        AddChild(new UI.FishingHud { Name = "FishingHud" });
        AddChild(new UI.Hotbar { Name = "Hotbar" });
        AddChild(new UI.MenuOverlay { Name = "MenuOverlay" });
        AddChild(new UI.QuestBookOverlay { Name = "QuestBookOverlay" });
        AddChild(new UI.DialogueOverlay { Name = "DialogueOverlay" });
        AddChild(new UI.TitlePauseOverlay { Name = "TitlePauseOverlay" });

        Resized += UpdateGrid;
        UpdateGrid();
    }

    public void LoadIsland(string scenePath, string regionId)
    {
        var packed = GD.Load<PackedScene>(scenePath);
        if (packed == null) return;

        _activeFaders.Clear();
        UpdateFadeOverlayState();

        if (_worldNode != null && GodotObject.IsInstanceValid(_worldNode))
        {
            RemoveChild(_worldNode);
            _worldNode.QueueFree();
        }
        _iso = null;
        _lighting = null;

        GameSession.Instance?.SetRegion(regionId);
        _worldNode = packed.Instantiate<Node3D>();
        AddChild(_worldNode);
        MoveChild(_worldNode, 6); // keep right after SubViewports, before UI TextureRects
        AudioManager.Instance?.PlaySfx("splash", volumeDb: -2f, pitchScale: 0.85f);
        AudioManager.Instance?.PlaySfx("level_up", volumeDb: -4f, pitchScale: 0.92f);
    }

    public override void _Process(double delta)
    {
        if (_iso != null && !GodotObject.IsInstanceValid(_iso)) _iso = null;
        if (_lighting != null && !GodotObject.IsInstanceValid(_lighting)) _lighting = null;
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        if (_iso == null) return;

        var basis = _iso.ViewBasis;
        var eye = _iso.EyePosition;

        float activeCamSize = CameraSize / Mathf.Max(0.25f, _iso.CurrentZoom);
        _colorCam.Size = activeCamSize;
        _idCam.Size = activeCamSize;
        _fadeColorCam.Size = activeCamSize;
        _fadeIdCam.Size = activeCamSize;
        float visibleCamSize = activeCamSize * _viewCells.Y / _totalCells.Y;
        _fxCam.Size = visibleCamSize;
        _charCam.Size = visibleCamSize;

        // World size of one glyph cell in camera space.
        float cellY = activeCamSize / _totalCells.Y;
        float cellX = cellY * CellWidth / CellHeight;

        // Snap the eye to a fixed lattice along the camera's right/up axes.
        float a = eye.Dot(basis.X), b = eye.Dot(basis.Y);
        float sa = Mathf.Round(a / cellX) * cellX, sb = Mathf.Round(b / cellY) * cellY;
        var snapped = eye + basis.X * (sa - a) + basis.Y * (sb - b);

        var xf = new Transform3D(basis, snapped);
        var smoothXf = new Transform3D(basis, eye);
        _colorCam.GlobalTransform = xf;
        _idCam.GlobalTransform = xf;
        _fadeColorCam.GlobalTransform = xf;
        _fadeIdCam.GlobalTransform = xf;
        _fxCam.GlobalTransform = smoothXf;
        _charCam.GlobalTransform = smoothXf;

        var cellOff = new Vector2((a - sa) / cellX, -(b - sb) / cellY);
        var cellOrig = new Vector2(Mathf.Round(a / cellX), -Mathf.Round(b / cellY));
        _material.SetShaderParameter("cell_offset", cellOff);
        _material.SetShaderParameter("cell_origin", cellOrig);
        _fadeMaterial.SetShaderParameter("cell_offset", cellOff);
        _fadeMaterial.SetShaderParameter("cell_origin", cellOrig);

        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as World.WorldLighting;
        if (_lighting != null)
        {
            _material.SetShaderParameter("bg_color", _lighting.CurrentBgColor);
            _material.SetShaderParameter("day_factor", _lighting.DayFactor);
            _fadeMaterial.SetShaderParameter("bg_color", _lighting.CurrentBgColor);
            _fadeMaterial.SetShaderParameter("day_factor", _lighting.DayFactor);
            _postMaterial.SetShaderParameter("day_factor", _lighting.DayFactor);
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.Keycode)
        {
            case Key.Equal: Resize(1); break;
            case Key.Minus: Resize(-1); break;
            case Key.F1:
                _debugView = (_debugView + 1) % 3;
                _material.SetShaderParameter("debug_view", _debugView);
                break;
            case Key.F3:
                ShowPerfOverlay = !ShowPerfOverlay;
                break;
        }
    }

    /// <summary>Intersects a screen-space mouse position with the horizontal water plane y = waterY.</summary>
    public bool ScreenToWaterPlane(Vector2 screenPos, float waterY, out Vector3 worldHit)
    {
        Vector3 origin = _fxCam.ProjectRayOrigin(screenPos);
        Vector3 dir = _fxCam.ProjectRayNormal(screenPos);
        if (Mathf.Abs(dir.Y) < 0.0001f)
        {
            worldHit = Vector3.Zero;
            return false;
        }
        float t = (waterY - origin.Y) / dir.Y;
        if (t < 0f)
        {
            worldHit = Vector3.Zero;
            return false;
        }
        worldHit = origin + dir * t;
        return true;
    }

    /// <summary>Intersects a screen-space mouse position against walkable land/piers first, then water.</summary>
    public bool ScreenToWorld(Vector2 screenPos, out Vector3 worldHit, out bool hitLand)
    {
        Vector3 origin = _fxCam.ProjectRayOrigin(screenPos);
        Vector3 dir = _fxCam.ProjectRayNormal(screenPos);
        if (Hookt.World.MapQuery.Instance != null)
            return Hookt.World.MapQuery.Instance.RaycastWorld(origin, dir, out worldHit, out hitLand);
        hitLand = false;
        return ScreenToWaterPlane(screenPos, Hookt.World.MapQuery.WaterY, out worldHit);
    }

    private void Resize(int step) => SetCellWidth(CellWidth + step);

    private void UpdateGrid()
    {
        int cols = Mathf.Max(1, Mathf.CeilToInt(Size.X / CellWidth));
        int rows = Mathf.Max(1, Mathf.CeilToInt(Size.Y / CellHeight));
        _viewCells = new Vector2I(cols, rows);
        _totalCells = new Vector2I(cols + 2, rows + 2);
        int ssY = SupersampleX * CellHeight / CellWidth;
        var vpSize = new Vector2I(_totalCells.X * SupersampleX, _totalCells.Y * ssY);
        var fullSize = new Vector2I(Mathf.Max(1, Mathf.RoundToInt(Size.X)), Mathf.Max(1, Mathf.RoundToInt(Size.Y)));

        _colorVp.Size = vpSize;
        _idVp.Size = vpSize;
        _fadeColorVp.Size = vpSize;
        _fadeIdVp.Size = vpSize;
        _fxVp.Size = fullSize;
        _charVp.Size = fullSize;

        _colorCam.Size = CameraSize;
        _idCam.Size = CameraSize;
        _fadeColorCam.Size = CameraSize;
        _fadeIdCam.Size = CameraSize;
        float visibleCamSize = CameraSize * _viewCells.Y / _totalCells.Y;
        _fxCam.Size = visibleCamSize;
        _charCam.Size = visibleCamSize;

        _material.SetShaderParameter("view_cells", new Vector2(cols, rows));
        _material.SetShaderParameter("total_cells", (Vector2)_totalCells);
        _fadeMaterial.SetShaderParameter("view_cells", new Vector2(cols, rows));
        _fadeMaterial.SetShaderParameter("total_cells", (Vector2)_totalCells);

        // Micro-ASCII character grid (~4x7 px cells, matching Cinder Vigil's keeper.js density).
        float charCols = Mathf.Max(32f, Mathf.Round(Size.X / 4f));
        float charRows = Mathf.Max(18f, Mathf.Round(Size.Y / 7f));
        _charMaterial.SetShaderParameter("char_cells", new Vector2(charCols, charRows));
    }

    private static void LoadRamps(ShaderMaterial target)
    {
        using var f = FileAccess.Open("res://render/glyph_ramps.json", FileAccess.ModeFlags.Read);
        using var doc = JsonDocument.Parse(f.GetAsText());
        var root = doc.RootElement;
        var mats = root.GetProperty("materials").EnumerateArray().ToArray();

        var gains = new float[16];
        var minOp = new float[16];
        var lens = new int[16];
        var jit = new float[16];
        foreach (var m in mats)
        {
            int id = m.GetProperty("id").GetInt32();
            gains[id] = m.GetProperty("gain").GetSingle();
            minOp[id] = m.GetProperty("minOpacity").GetSingle();
            jit[id] = m.TryGetProperty("jitter", out var j) ? j.GetSingle() : 0f;
            lens[id] = new System.Globalization.StringInfo(m.GetProperty("ramp").GetString()!).LengthInTextElements;
        }
        target.SetShaderParameter("atlas_cols", root.GetProperty("columns").GetInt32());
        target.SetShaderParameter("atlas_rows", mats.Length);
        target.SetShaderParameter("gains", gains);
        target.SetShaderParameter("min_opacity", minOp);
        target.SetShaderParameter("ramp_len", lens);
        target.SetShaderParameter("jitter", jit);
    }

    private static SubViewport MakeViewport(string name, bool transparent = false) => new()
    {
        Name = name,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        Msaa3D = Viewport.Msaa.Disabled,
        TransparentBg = transparent,
    };

    private Camera3D MakeCamera(uint cullMask, Godot.Environment? env) => new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal,
        Size = CameraSize,
        Near = 0.1f,
        Far = 300f,
        CullMask = cullMask,
        Environment = env,
    };
}
