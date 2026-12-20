using Godot;

namespace Hookt;

/// <summary>
/// Hosts the 3D world in a SubViewport and displays it through the ASCII grid shader.
/// One glyph cell = CellWidth x CellHeight screen pixels. The world is rendered at
/// 2x cell resolution (supersampled) and averaged per cell in the shader.
/// </summary>
public partial class AsciiView : Control
{
    [Export] public PackedScene World = null!;
    [Export] public int CellWidth = 8;
    [Export] public int CellHeight = 16;
    [Export] public int Supersample = 2;

    private SubViewport _viewport = null!;
    private TextureRect _display = null!;
    private ShaderMaterial _material = null!;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);

        _viewport = new SubViewport { RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(_viewport);
        _viewport.AddChild(World.Instantiate());

        _material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://render/shaders/ascii_grid.gdshader"),
        };
        _material.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));

        _display = new TextureRect
        {
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Material = _material,
        };
        _display.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_display);

        Resized += UpdateGrid;
        UpdateGrid();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } k)
        {
            if (k.Keycode == Key.Equal) Resize(1);
            else if (k.Keycode == Key.Minus) Resize(-1);
        }
    }

    // +/- change glyph size (keeps 1:2 aspect).
    private void Resize(int step)
    {
        CellWidth = Mathf.Clamp(CellWidth + step, 4, 20);
        CellHeight = CellWidth * 2;
        UpdateGrid();
    }

    private void UpdateGrid()
    {
        var size = Size;
        int cols = Mathf.Max(1, Mathf.CeilToInt(size.X / CellWidth));
        int rows = Mathf.Max(1, Mathf.CeilToInt(size.Y / CellHeight));
        _viewport.Size = new Vector2I(cols * Supersample, rows * Supersample);
        _material.SetShaderParameter("grid", new Vector2(cols, rows));
    }
}
