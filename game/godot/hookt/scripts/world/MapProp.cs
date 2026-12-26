#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Render;

namespace Hookt.World;

public enum MapPropKind
{
    OakTree,
    PineTree,
    BoulderCluster,
    Campfire,
    LanternPost,
    MerchantStall,
    Custom,
}

/// <summary>
/// Lightweight runtime behavior for modular props (trees, rocks, campfires, lanterns, stalls).
/// All prop geometry lives directly as real, editable MeshInstance3D & OmniLight3D nodes inside
/// each scene (scenes/props/*.tscn) so you can freely move, rotate, non-uniformly scale, or
/// reshape every individual part in the Godot 3D Editor.
/// At runtime:
///  - Tags child meshes on IdLayer for ascii_grid.gdshader.
///  - When the player walks behind this prop, moves the intact ASCII prop onto FadeWorldLayer/FadeIdLayer
///    and smoothly eases its opacity (1.0 -> 0.37) RIGHT OVER the crisp micro-ASCII character,
///    matching Cinder Vigil's unmistakable translucent foreground occlusion look.
/// </summary>
[GlobalClass]
public partial class MapProp : Node3D
{
    [Export] public MapPropKind Kind = MapPropKind.Custom;
    [Export] public bool RegisterObstacle = true;
    [Export] public bool CylinderObstacle = true;
    [Export] public Vector3 ObstacleHalfExtents = new(0.55f, 1.5f, 0.55f);
    [Export] public bool IsFireSource = false;
    [Export] public Vector3 FireLocalOffset = new(0f, 0.45f, 0f);

    /// <summary>When true, smoothly fades this intact ASCII prop over the player when behind it.</summary>
    [Export] public bool FadeWhenOccludingPlayer = true;
    [Export(PropertyHint.Range, "0.10,0.85,0.02")] public float FadedOpacity = 0.46f;
    [Export(PropertyHint.Range, "2.0,20.0,0.5")] public float FadeSpeed = 9.0f;

    /// <summary>Legacy convenience property kept only for procedural IslandBuilder compatibility.</summary>
    public float PropScale
    {
        get => Scale.X;
        set => Scale = Vector3.One * value;
    }

    private readonly List<(MeshInstance3D Mesh, MeshInstance3D? IdMirror)> _parts = new();
    private Aabb _worldBounds;
    private bool _canFade;
    private float _fade;
    private bool _inFadeLayer;
    private Node3D? _player;
    private IsoCamera? _iso;
    private AsciiView? _view;

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;

        TagChildMeshes(this);
        ComputeWorldBounds();
        _canFade = FadeWhenOccludingPlayer && Kind != MapPropKind.Campfire && _parts.Count > 0 && _worldBounds.Size.Y > 0.75f;

        if (RegisterObstacle && ObstacleHalfExtents != Vector3.Zero)
            MapQuery.Instance?.RegisterObstacle(this, ObstacleHalfExtents, CylinderObstacle);

        if (IsFireSource)
            MapQuery.Instance?.RegisterFire(GlobalTransform * FireLocalOffset);

        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        if (lighting != null)
            RegisterChildLights(this, lighting);
    }

    public override void _ExitTree()
    {
        if (_inFadeLayer)
            _view?.ReportPropFade(GetInstanceId(), 1.0f, active: false);
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint() || !_canFade) return;

        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as AsciiView;
        if (_player == null || _iso == null || _view == null) return;

        Vector3 playerCenter = _player.GlobalPosition + new Vector3(0f, 1.0f, 0f);
        bool occluding = IsOccludingPlayer(playerCenter, _iso.ViewBasis);
        float target = occluding ? 1.0f : 0.0f;

        float dt = Mathf.Min(0.05f, (float)delta);
        _fade = Mathf.Lerp(_fade, target, 1f - Mathf.Exp(-dt * FadeSpeed));
        if (Mathf.Abs(_fade - target) < 0.004f) _fade = target;

        if (_fade > 0.002f)
        {
            if (!_inFadeLayer)
            {
                SetFadeLayer(true);
                _inFadeLayer = true;
            }
            float opacity = Mathf.Lerp(1.0f, FadedOpacity, _fade);
            _view.ReportPropFade(GetInstanceId(), opacity, active: true);
        }
        else if (_inFadeLayer)
        {
            SetFadeLayer(false);
            _inFadeLayer = false;
            _view.ReportPropFade(GetInstanceId(), 1.0f, active: false);
        }
    }

    private void SetFadeLayer(bool faded)
    {
        uint worldMask = faded ? GlyphTag.FadeWorldLayer : GlyphTag.WorldLayer;
        uint idMask = faded ? GlyphTag.FadeIdLayer : GlyphTag.IdLayer;
        for (int i = 0; i < _parts.Count; i++)
        {
            var (mesh, mirror) = _parts[i];
            mesh.Layers = worldMask;
            if (mirror != null) mirror.Layers = idMask;
        }
    }

    private bool IsOccludingPlayer(Vector3 playerCenter, Basis camBasis)
    {
        Vector3 right = camBasis.X;
        Vector3 up = camBasis.Y;
        Vector3 towardCam = camBasis.Z;

        float px = playerCenter.Dot(right);
        float py = playerCenter.Dot(up);
        float pz = playerCenter.Dot(towardCam);

        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        float maxZ = float.NegativeInfinity;

        Vector3 bPos = _worldBounds.Position;
        Vector3 bSize = _worldBounds.Size;
        for (int ix = 0; ix < 2; ix++)
        for (int iy = 0; iy < 2; iy++)
        for (int iz = 0; iz < 2; iz++)
        {
            Vector3 corner = bPos + new Vector3(bSize.X * ix, bSize.Y * iy, bSize.Z * iz);
            float cx = corner.Dot(right);
            float cy = corner.Dot(up);
            float cz = corner.Dot(towardCam);
            if (cx < minX) minX = cx;
            if (cx > maxX) maxX = cx;
            if (cy < minY) minY = cy;
            if (cy > maxY) maxY = cy;
            if (cz > maxZ) maxZ = cz;
        }

        // Prop's base/center must be in front of the player along the camera view axis.
        float propRefZ = Mathf.Max(GlobalPosition.Dot(towardCam), _worldBounds.GetCenter().Dot(towardCam));
        if (propRefZ < pz - 0.15f || maxZ < pz + 0.10f) return false;

        // Generous silhouette pad so the prop transitions smoothly BEFORE overlapping the character.
        const float padX = 0.65f;
        const float padY = 0.70f;
        return px >= minX - padX && px <= maxX + padX
            && py >= minY - padY && py <= maxY + padY;
    }

    private void ComputeWorldBounds()
    {
        bool hasAny = false;
        Aabb total = default;
        for (int i = 0; i < _parts.Count; i++)
        {
            var mi = _parts[i].Mesh;
            if (mi.Mesh == null) continue;
            var local = mi.Mesh.GetAabb();
            if (local.Size == Vector3.Zero) continue;
            var world = mi.GlobalTransform * local;
            total = hasAny ? total.Merge(world) : world;
            hasAny = true;
        }
        _worldBounds = total;
    }

    private void TagChildMeshes(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Name != "IdMirror")
            {
                GlyphTag.Tag(mi, InferMaterial(mi));
                _parts.Add((mi, mi.GetNodeOrNull<MeshInstance3D>("IdMirror")));
            }
            else
            {
                TagChildMeshes(child);
            }
        }
    }

    private GlyphMat InferMaterial(MeshInstance3D mi)
    {
        if (mi.MaterialOverride is ShaderMaterial sm)
        {
            var v = sm.GetShaderParameter("material_row");
            if (v.VariantType == Variant.Type.Int)
            {
                int row = v.AsInt32();
                if (row >= 1 && row <= 8) return (GlyphMat)row;
            }
        }
        return Kind switch
        {
            MapPropKind.OakTree or MapPropKind.PineTree => GlyphMat.Foliage,
            MapPropKind.BoulderCluster => GlyphMat.Stone,
            MapPropKind.Campfire => GlyphMat.Fire,
            _ => GlyphMat.Wood,
        };
    }

    private static void RegisterChildLights(Node node, WorldLighting lighting)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is OmniLight3D omni)
                lighting.RegisterExistingPointLight(omni);
            else
                RegisterChildLights(child, lighting);
        }
    }
}
