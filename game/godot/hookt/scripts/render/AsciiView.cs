#nullable enable
using System.Linq;
using System.Text.Json;
using Godot;

namespace Hookt.Render;

/// <summary>
/// ASCII renderer host.
/// - Colour SubViewport renders the lit world (layer 1).
/// - ID SubViewport renders material-id mirrors (layer 2) from the same camera.
/// - Both cameras are snapped to the glyph grid in camera space; the sub-cell remainder is
///   passed to the shader so scrolling stays smooth while glyphs stay locked to the world.
/// Keys: +/- glyph size, F1 cycle debug view (glyphs / material ids / raw scene).
/// </summary>
public partial class AsciiView : Control
{
    [Export] public PackedScene World = null!;
    [Export] public int CellWidth = 8;
    [Export] public int CellHeight = 16;
    [Export] public int SupersampleX = 2; // texels per cell horizontally; vertical = X * CellHeight / CellWidth
    [Export] public float CameraSize = 18f; // world units visible vertically

    private SubViewport _colorVp = null!, _idVp = null!, _fxVp = null!;
    private Camera3D _colorCam = null!, _idCam = null!, _fxCam = null!;
    private ShaderMaterial _material = null!;
    private ShaderMaterial _postMaterial = null!;
    private IsoCamera? _iso;
    private World.WorldLighting? _lighting;
    private Vector2I _viewCells, _totalCells;
    private int _debugView;
    private float _outlineStrength = 0.6f;
    private float _bloomStrength = 0.45f;
    private float _vignetteStrength = 0.55f;

    public Vector2I ViewCells => _viewCells;
    public bool ShowPerfOverlay { get; set; }

    public float OutlineStrength
    {
        get => _outlineStrength;
        set
        {
            _outlineStrength = Mathf.Clamp(value, 0f, 1.2f);
            _material?.SetShaderParameter("outline_strength", _outlineStrength);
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

    public override void _Ready()
    {
        AddToGroup("ascii_view");
        ProcessPriority = 100; // after gameplay moved the IsoCamera
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _colorVp = MakeViewport("ColorView");
        _idVp = MakeViewport("IdView");
        _fxVp = MakeViewport("FxView", transparent: true);
        AddChild(_colorVp);
        AddChild(_idVp);
        AddChild(_fxVp);
        // Host the 3D world directly under the root viewport so input & mouse coordinates
        // work natively; all SubViewports share the same default World3D.
        AddChild(World.Instantiate());

        _colorCam = MakeCamera(GlyphTag.WorldLayer, null);
        _colorVp.AddChild(_colorCam);
        _idCam = MakeCamera(GlyphTag.IdLayer, new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        });
        _idVp.AddChild(_idCam);
        _fxCam = MakeCamera(GlyphTag.FxLayer, new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        });
        _fxVp.AddChild(_fxCam);
        _colorCam.Current = true;
        _idCam.Current = true;
        _fxCam.Current = true;

        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/ascii_grid.gdshader") };
        _material.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        _material.SetShaderParameter("id_tex", _idVp.GetTexture());
        LoadRamps();

        var display = new TextureRect
        {
            Texture = _colorVp.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear,
            Material = _material,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        display.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(display);

        // Full-res free-glyph FX layer composited smoothly on top of the grid pass.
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

        // Post-processing pass: soft bloom around bright glyphs/sparks + radial vignette.
        _postMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/post_process.gdshader") };
        _postMaterial.SetShaderParameter("bloom_strength", _bloomStrength);
        _postMaterial.SetShaderParameter("vignette_strength", _vignetteStrength);
        _material.SetShaderParameter("outline_strength", _outlineStrength);
        var post = new ColorRect
        {
            Name = "PostProcess",
            Material = _postMaterial,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        post.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(post);

        // Crisp monospace UI layer above post-processing.
        AddChild(new UI.FishingHud { Name = "FishingHud" });
        AddChild(new UI.Hotbar { Name = "Hotbar" });
        AddChild(new UI.MenuOverlay { Name = "MenuOverlay" });
        AddChild(new UI.TitlePauseOverlay { Name = "TitlePauseOverlay" });

        Resized += UpdateGrid;
        UpdateGrid();
    }

    public override void _Process(double delta)
    {
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        if (_iso == null) return;

        var basis = _iso.ViewBasis;
        var eye = _iso.EyePosition;

        // World size of one glyph cell in camera space.
        float cellY = CameraSize / _totalCells.Y;
        float cellX = cellY * CellWidth / CellHeight;

        // Snap the eye to a fixed lattice along the camera's right/up axes.
        float a = eye.Dot(basis.X), b = eye.Dot(basis.Y);
        float sa = Mathf.Round(a / cellX) * cellX, sb = Mathf.Round(b / cellY) * cellY;
        var snapped = eye + basis.X * (sa - a) + basis.Y * (sb - b);

        var xf = new Transform3D(basis, snapped);
        _colorCam.GlobalTransform = xf;
        _idCam.GlobalTransform = xf;
        // FX camera uses the unsnapped smooth transform so free glyphs glide smoothly.
        _fxCam.GlobalTransform = new Transform3D(basis, eye);
        _material.SetShaderParameter("cell_offset", new Vector2((a - sa) / cellX, -(b - sb) / cellY));
        _material.SetShaderParameter("cell_origin", new Vector2(Mathf.Round(a / cellX), -Mathf.Round(b / cellY)));

        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as World.WorldLighting;
        if (_lighting != null)
        {
            _material.SetShaderParameter("bg_color", _lighting.CurrentBgColor);
            _material.SetShaderParameter("day_factor", _lighting.DayFactor);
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

    private void Resize(int step) => SetCellWidth(CellWidth + step);

    private void UpdateGrid()
    {
        int cols = Mathf.Max(1, Mathf.CeilToInt(Size.X / CellWidth));
        int rows = Mathf.Max(1, Mathf.CeilToInt(Size.Y / CellHeight));
        _viewCells = new Vector2I(cols, rows);
        _totalCells = new Vector2I(cols + 2, rows + 2); // 1-cell margin each side for scrolling
        int ssY = SupersampleX * CellHeight / CellWidth;
        var vpSize = new Vector2I(_totalCells.X * SupersampleX, _totalCells.Y * ssY);
        _colorVp.Size = vpSize;
        _idVp.Size = vpSize;
        _fxVp.Size = new Vector2I(Mathf.Max(1, Mathf.RoundToInt(Size.X)), Mathf.Max(1, Mathf.RoundToInt(Size.Y)));
        _colorCam.Size = CameraSize;
        _idCam.Size = CameraSize;
        // Match exact world-units-per-pixel of the visible (margin-trimmed) grid viewport.
        _fxCam.Size = CameraSize * _viewCells.Y / _totalCells.Y;
        _material.SetShaderParameter("view_cells", new Vector2(cols, rows));
        _material.SetShaderParameter("total_cells", (Vector2)_totalCells);
    }

    private void LoadRamps()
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
        _material.SetShaderParameter("atlas_cols", root.GetProperty("columns").GetInt32());
        _material.SetShaderParameter("atlas_rows", mats.Length);
        _material.SetShaderParameter("gains", gains);
        _material.SetShaderParameter("min_opacity", minOp);
        _material.SetShaderParameter("ramp_len", lens);
        _material.SetShaderParameter("jitter", jit);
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
