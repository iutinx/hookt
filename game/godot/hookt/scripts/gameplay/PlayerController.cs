#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Hookt.Render;
using Hookt.World;

namespace Hookt.Gameplay;

/// <summary>
/// Player controller with first-class skeletal .glb humanoid support:
///  - Automatically loads res://assets/characters/player.glb (or exported CharacterScene)
///  - Preserves original albedo textures/colors and applies character_ascii.gdshader + world-depth occlusion
///  - Smoothly crossfades AnimationPlayer tracks (Idle, Walk, Cast, Reel) by flexible name matching
///  - Attaches the flexing fishing rod directly to the Skeleton3D's right-hand bone via BoneAttachment3D
///  - Falls back cleanly to a minimal sleek placeholder silhouette until player.glb is added.
/// </summary>
public partial class PlayerController : Node3D
{
    public const string DefaultModelPath = "res://assets/characters/player.glb";

    [Export] public float MoveSpeed = 5.5f;
    [Export] public PackedScene? CharacterScene;
    [Export] public float TargetHeight = 1.85f;
    [Export] public float ModelYawOffsetDeg = 0f; // set to 180 if your Blender/Mixamo rig faces -Z
    [Export] public Vector3 RodBoneOffset = new(0f, 0.04f, 0.04f);
    [Export] public Vector3 RodBoneRotationDeg = new(0f, 0f, 0f);

    public bool MovementLocked { get; set; }
    public Vector3 FacingDir { get; private set; } = new(0f, 0f, 1f);
    public Vector3 RodTipWorldPos => _rodTip.GlobalPosition;

    private Node3D _visual = null!;
    private Node3D _rodPivot = null!;
    private Node3D _rodSeg2 = null!, _rodSeg3 = null!;
    private Node3D _reelCrank = null!;
    private Node3D _rodTip = null!;

    // Skeletal / unrigged .glb runtime state
    private bool _usingGlbModel;
    private bool _hasSkeleton;
    private AnimationPlayer? _animPlayer;
    private string? _animIdle, _animWalk, _animCast, _animReel;
    private string _activeAnim = "";
    private float _walkCycle;
    private float _bodyLean;

    // Minimal fallback rig state (used only before player.glb is dropped in)
    private Node3D? _fallbackBody;

    private readonly List<ShaderMaterial> _charMats = new();
    private readonly List<ShaderMaterial> _deformMats = new();
    private readonly List<ShaderMaterial> _rodShaftMats = new();
    private Shader? _charShader;

    private UI.MenuOverlay? _menu;
    private UI.TitlePauseOverlay? _titlePause;
    private FishingController? _fishing;
    private WorldLighting? _lighting;
    private AsciiView? _view;

    private float _animTime;
    private float _speedSmooth;
    private float _castWhipTimer;
    private string _lastRodId = "";

    public override void _Ready()
    {
        AddToGroup("player");
        var spawn = MapQuery.Instance?.SpawnPosition ?? new Vector3(4.0f, 0.35f, 13.5f);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--spawn=")) continue;
            var parts = arg["--spawn=".Length..].Split(',');
            if (parts.Length == 2
                && float.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out float sx)
                && float.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out float sz))
            {
                spawn = new Vector3(sx, spawn.Y, sz);
            }
        }
        Position = new Vector3(spawn.X, IslandGeometry.GroundHeight(spawn.X, spawn.Z), spawn.Z);
        _charShader = GD.Load<Shader>("res://render/shaders/character_ascii.gdshader");

        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        if (!TryLoadSkeletalModel())
            BuildFallbackPlaceholder();
    }

    public void FacePoint(Vector3 worldPoint)
    {
        var d = new Vector3(worldPoint.X - GlobalPosition.X, 0f, worldPoint.Z - GlobalPosition.Z);
        if (d.LengthSquared() > 0.001f)
        {
            FacingDir = d.Normalized();
            _visual.Rotation = new Vector3(0f, Mathf.Atan2(FacingDir.X, FacingDir.Z), 0f);
        }
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.05f, (float)delta);
        _animTime += dt;

        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as UI.MenuOverlay;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as UI.TitlePauseOverlay;
        _fishing ??= GetTree().GetFirstNodeInGroup("fishing_controller") as FishingController;
        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as AsciiView;

        SyncShaderParams();
        SyncRodColors();

        bool canMove = !MovementLocked && !(_menu?.IsOpen ?? false) && !(_titlePause?.IsBlockingGameplay ?? false);
        bool isMoving = false;

        if (canMove)
        {
            var input = Vector2.Zero;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) input.Y -= 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) input.Y += 1;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) input.X -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) input.X += 1;

            if (input != Vector2.Zero)
            {
                isMoving = true;
                var dir = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, Mathf.DegToRad(45f)).Normalized();
                var step = dir * MoveSpeed * dt;
                var p = Position;

                if (IslandGeometry.IsWalkable(p.X + step.X, p.Z, p.Y)) p.X += step.X;
                if (IslandGeometry.IsWalkable(p.X, p.Z + step.Z, p.Y)) p.Z += step.Z;
                p.Y = Mathf.Lerp(p.Y, IslandGeometry.GroundHeight(p.X, p.Z, p.Y), Mathf.Min(1f, dt * 18f));
                Position = p;

                FacingDir = dir;
                float targetYaw = Mathf.Atan2(dir.X, dir.Z);
                _visual.Rotation = new Vector3(0f, Mathf.LerpAngle(_visual.Rotation.Y, targetYaw, Mathf.Min(1f, dt * 12f)), 0f);
            }
        }

        _speedSmooth = Mathf.Lerp(_speedSmooth, isMoving ? 1f : 0f, Mathf.Min(1f, dt * 10f));
        UpdateAnimations(dt);
    }

    // =========================================================================
    // 1. SKELETAL .GLB LOADER (Mixamo / Blender / Quaternius)
    // =========================================================================
    private bool TryLoadSkeletalModel()
    {
        PackedScene? scene = CharacterScene;
        if (scene == null && ResourceLoader.Exists(DefaultModelPath))
            scene = GD.Load<PackedScene>(DefaultModelPath);
        if (scene == null) return false;

        var modelWrap = new Node3D { Name = "CharacterModelWrap", RotationDegrees = new Vector3(0f, ModelYawOffsetDeg, 0f) };
        var modelRoot = scene.Instantiate<Node3D>();
        modelRoot.Name = "CharacterModel";
        modelWrap.AddChild(modelRoot);
        _visual.AddChild(modelWrap);

        // Auto-normalize any .glb (even cm-scale Sketchfab/FBX exports) to TargetHeight with feet at Y = 0!
        if (TryComputeHierarchyAabb(modelRoot, out var bounds) && bounds.Size.Y > 0.001f)
        {
            float scale = TargetHeight / bounds.Size.Y;
            modelRoot.Scale = Vector3.One * scale;
            Vector3 center = bounds.GetCenter();
            modelRoot.Position = new Vector3(-center.X * scale, -bounds.Position.Y * scale, -center.Z * scale);
            GD.Print($"[PlayerController] Normalized .glb bounds {bounds.Size} -> scale {scale:F4}");
        }

        // Wire AnimationPlayer if present (rigged Mixamo/Blender .glb).
        _animPlayer = FindFirst<AnimationPlayer>(modelRoot);
        if (_animPlayer != null)
        {
            var anims = _animPlayer.GetAnimationList();
            _animIdle = MatchAnim(anims, "idle", "stand", "breath");
            _animWalk = MatchAnim(anims, "walk", "run", "jog", "move");
            _animCast = MatchAnim(anims, "cast", "throw", "swing");
            _animReel = MatchAnim(anims, "reel", "pull", "fish", "fight");
        }

        var skel = FindFirst<Skeleton3D>(modelRoot);
        _hasSkeleton = skel != null;

        // Apply character_ascii.gdshader (preserving UV textures + smooth vertex deform for unrigged .glb).
        ApplyAsciiShaderRecursive(modelRoot, enableProceduralDeform: !_hasSkeleton);

        // Attach the flexing fishing rod to the right-hand bone (or ergonomic side hand anchor if unrigged).
        Node3D rodParent = _visual;
        Vector3 rodLocalPos = new(0.46f, TargetHeight * 0.56f, 0.20f);
        Vector3 rodLocalRot = Vector3.Zero;
        if (skel != null)
        {
            string? handBone = FindRightHandBone(skel);
            if (handBone != null)
            {
                var attach = new BoneAttachment3D { Name = "RightHandAttachment", BoneName = handBone };
                skel.AddChild(attach);
                rodParent = attach;
                rodLocalPos = RodBoneOffset;
                rodLocalRot = RodBoneRotationDeg;
            }
        }

        BuildFishingRod(rodParent, rodLocalPos, rodLocalRot);
        _usingGlbModel = true;
        return true;
    }

    private static bool TryComputeHierarchyAabb(Node root, out Aabb combined)
    {
        bool hasAny = false;
        combined = default;
        AccumulateAabb(root, Transform3D.Identity, ref hasAny, ref combined);
        return hasAny;
    }

    private static void AccumulateAabb(Node node, Transform3D parentXf, ref bool hasAny, ref Aabb combined)
    {
        Transform3D xf = parentXf;
        if (node is Node3D n3) xf = parentXf * n3.Transform;
        if (node is MeshInstance3D { Mesh: not null } mi)
        {
            var aabb = xf * mi.Mesh.GetAabb();
            combined = hasAny ? combined.Merge(aabb) : aabb;
            hasAny = true;
        }
        foreach (Node c in node.GetChildren())
            AccumulateAabb(c, xf, ref hasAny, ref combined);
    }

    private void ApplyAsciiShaderRecursive(Node node, bool enableProceduralDeform)
    {
        if (node is MeshInstance3D { Mesh: not null } mi)
        {
            // Add a shadow-only copy on WorldLayer so the character casts a real ground shadow.
            mi.Layers = GlyphTag.WorldLayer;
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;

            int surfCount = mi.Mesh.GetSurfaceCount();
            for (int s = 0; s < surfCount; s++)
            {
                var orig = mi.GetActiveMaterial(s);
                Color col = Colors.White;
                Texture2D? tex = null;
                if (orig is BaseMaterial3D bm)
                {
                    col = bm.AlbedoColor;
                    tex = bm.AlbedoTexture;
                }
                var asciiMat = MakeCharMaterial(col, emission: 0.10f, albedoTex: tex);
                if (enableProceduralDeform)
                {
                    asciiMat.SetShaderParameter("procedural_deform", true);
                    asciiMat.SetShaderParameter("char_height", TargetHeight);
                    _deformMats.Add(asciiMat);
                }
                mi.SetSurfaceOverrideMaterial(s, asciiMat);
            }
        }

        foreach (Node child in node.GetChildren())
            ApplyAsciiShaderRecursive(child, enableProceduralDeform);
    }

    private static string? FindRightHandBone(Skeleton3D skel)
    {
        string[] candidates =
        [
            "mixamorig:RightHand", "mixamorig_RightHand", "RightHand", "Hand.R", "hand.R",
            "Hand_R", "hand_r", "Right_Hand", "R_Hand", "Bip01_R_Hand", "DEF-hand.R",
        ];
        int count = skel.GetBoneCount();
        foreach (string c in candidates)
        {
            int idx = skel.FindBone(c);
            if (idx >= 0) return skel.GetBoneName(idx);
        }
        // Fallback substring search
        for (int i = 0; i < count; i++)
        {
            string b = skel.GetBoneName(i);
            string low = b.ToLowerInvariant();
            if (low.Contains("hand") && (low.Contains("right") || low.EndsWith(".r") || low.EndsWith("_r")))
                return b;
        }
        return null;
    }

    private static string? MatchAnim(string[] list, params string[] keywords)
    {
        foreach (string kw in keywords)
        {
            foreach (string a in list)
                if (a.Contains(kw, StringComparison.OrdinalIgnoreCase)) return a;
        }
        return null;
    }

    private static T? FindFirst<T>(Node root) where T : Node
    {
        if (root is T match) return match;
        foreach (Node c in root.GetChildren())
        {
            var found = FindFirst<T>(c);
            if (found != null) return found;
        }
        return null;
    }

    // =========================================================================
    // 2. SLEEK HOODED/CLOAKED TRAVELER (default built-in sculpted ArrayMesh)
    // =========================================================================
    private void BuildFallbackPlaceholder()
    {
        _visual.AddChild(new MeshInstance3D
        {
            Name = "GroundShadow",
            Mesh = new CapsuleMesh { Radius = 0.32f, Height = 1.65f },
            Position = new Vector3(0f, 0.82f, 0f),
            Layers = GlyphTag.WorldLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
        });

        _fallbackBody = new Node3D { Name = "CloakedTraveler", Scale = Vector3.One * 1.18f };
        _visual.AddChild(_fallbackBody);

        // Cinder Vigil (keeper.js) inspired silhouette: wide woven straw kasa hat + pleated slate-blue robe
        // + warm crimson-amber front shawl + crisp Fresnel rim highlights.
        AddDeformPart(_fallbackBody, "DrapedCloak", CloakedTravelerMesh.BuildCloakMesh(), Vector3.Zero, "364256", 0.02f, rimStrength: 1.05f, clothStyle: 0);
        AddDeformPart(_fallbackBody, "FrontShawl", CloakedTravelerMesh.BuildFrontShawlMesh(), Vector3.Zero, "d89a70", 0.04f, rimStrength: 0.80f, clothStyle: 2);
        AddDeformPart(_fallbackBody, "KasaHat", CloakedTravelerMesh.BuildKasaHatMesh(), Vector3.Zero, "e8dfc8", 0.04f, rimStrength: 1.25f, clothStyle: 1);
        // Shadowed head beneath the wide hat brim + dark boots peeking beneath the hem.
        AddDeformPart(_fallbackBody, "HeadUnderHat", new SphereMesh { Radius = 0.13f, Height = 0.24f }, new Vector3(0f, 1.42f, 0.03f), "1c2230", 0.02f, rimStrength: 0.45f, clothStyle: 0);
        AddDeformPart(_fallbackBody, "BootL", new CapsuleMesh { Radius = 0.075f, Height = 0.22f }, new Vector3(-0.12f, 0.09f, 0.04f), "2a2224", 0.04f, rotXDeg: 90f, rimStrength: 0.55f, clothStyle: 0);
        AddDeformPart(_fallbackBody, "BootR", new CapsuleMesh { Radius = 0.075f, Height = 0.22f }, new Vector3(0.12f, 0.09f, 0.04f), "2a2224", 0.04f, rotXDeg: 90f, rimStrength: 0.55f, clothStyle: 0);

        // Ergonomic flexing fishing rod emerging cleanly from the right cloak fold.
        BuildFishingRod(_fallbackBody, new Vector3(0.30f, 0.96f, 0.18f), Vector3.Zero);
    }

    private void AddDeformPart(Node3D parent, string name, Mesh mesh, Vector3 pos, string hex, float emission, float rotXDeg = 0f, float rimStrength = 0.85f, int clothStyle = 0)
    {
        var mat = MakeCharMaterial(new Color(hex), emission, rimStrength: rimStrength, clothStyle: clothStyle);
        mat.SetShaderParameter("procedural_deform", true);
        mat.SetShaderParameter("char_height", TargetHeight);
        _deformMats.Add(mat);
        parent.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            RotationDegrees = new Vector3(rotXDeg, 0f, 0f),
            MaterialOverride = mat,
            Layers = GlyphTag.CharLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // =========================================================================
    // 3. FLEXING FISHING ROD (shared by both .glb rig and fallback)
    // =========================================================================
    private void BuildFishingRod(Node3D parent, Vector3 localPos, Vector3 localRotDeg)
    {
        _rodPivot = new Node3D
        {
            Name = "RodPivot",
            Position = localPos,
            RotationDegrees = localRotDeg,
        };
        parent.AddChild(_rodPivot);

        AddPart(_rodPivot, "CorkGrip", new CapsuleMesh { Radius = 0.044f, Height = 0.44f }, new Vector3(0f, 0f, 0.02f), "d6aa6e", 0.12f, rotXDeg: 90f);
        AddPart(_rodPivot, "ReelStem", new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.10f }, new Vector3(0f, -0.055f, 0.22f), "9ab0cc", 0.16f);
        AddPart(_rodPivot, "ReelSpool", new CylinderMesh { TopRadius = 0.080f, BottomRadius = 0.080f, Height = 0.11f }, new Vector3(0f, -0.12f, 0.24f), "b8cce6", 0.20f, rotXDeg: 90f);
        _reelCrank = new Node3D { Name = "ReelCrank", Position = new Vector3(-0.075f, -0.12f, 0.22f) };
        _rodPivot.AddChild(_reelCrank);
        AddPart(_reelCrank, "CrankArm", new CapsuleMesh { Radius = 0.020f, Height = 0.13f }, new Vector3(0f, 0.05f, 0f), "ffd166", 0.26f);

        AddRodSegment(_rodPivot, "RodSeg1", 0.052f, 0.040f, 1.05f, new Vector3(0f, 0f, 0.72f));

        _rodSeg2 = new Node3D { Name = "RodSeg2Pivot", Position = new Vector3(0f, 0f, 1.24f) };
        _rodPivot.AddChild(_rodSeg2);
        AddRodSegment(_rodSeg2, "RodSeg2", 0.040f, 0.030f, 0.95f, new Vector3(0f, 0f, 0.47f));

        _rodSeg3 = new Node3D { Name = "RodSeg3Pivot", Position = new Vector3(0f, 0f, 0.94f) };
        _rodSeg2.AddChild(_rodSeg3);
        AddRodSegment(_rodSeg3, "RodSeg3", 0.030f, 0.022f, 0.85f, new Vector3(0f, 0f, 0.42f));

        AddPart(_rodSeg3, "TipGuide", new SphereMesh { Radius = 0.050f, Height = 0.10f }, new Vector3(0f, 0f, 0.85f), "fff2c6", 0.55f);

        _rodTip = new Node3D { Name = "RodTip", Position = new Vector3(0f, 0f, 0.86f) };
        _rodSeg3.AddChild(_rodTip);
    }

    private void UpdateAnimations(float dt)
    {
        var fState = _fishing?.State ?? FishingState.Idle;
        if (fState == FishingState.Casting)
            _castWhipTimer = Mathf.Min(1f, _castWhipTimer + dt * 3.5f);
        else
            _castWhipTimer = 0f;

        if (_usingGlbModel && _hasSkeleton && _animPlayer != null)
        {
            string? desired = fState switch
            {
                FishingState.Charging or FishingState.Casting => _animCast ?? _animIdle,
                FishingState.Reeling or FishingState.Biting => _animReel ?? _animIdle,
                _ => _speedSmooth > 0.15f ? (_animWalk ?? _animIdle) : _animIdle,
            };
            if (desired != null && desired != _activeAnim)
            {
                _activeAnim = desired;
                _animPlayer.Play(desired, customBlend: 0.22);
            }
        }
        else if (_deformMats.Count > 0)
        {
            // Smooth fluid cloth flutter, glide stride, breathing, and cast/reel lean!
            _walkCycle += dt * (8.0f * _speedSmooth);
            float targetLean = fState switch
            {
                FishingState.Charging => -0.55f * (_fishing?.Charge ?? 0f),
                FishingState.Casting => 0.45f,
                FishingState.Biting => -0.45f,
                FishingState.Reeling => -0.52f + Mathf.Sin(_animTime * 8.5f) * 0.12f,
                _ => 0.28f * _speedSmooth,
            };
            _bodyLean = Mathf.Lerp(_bodyLean, targetLean, Mathf.Min(1f, dt * 8f));
            for (int i = 0; i < _deformMats.Count; i++)
            {
                var m = _deformMats[i];
                m.SetShaderParameter("walk_cycle", _walkCycle);
                m.SetShaderParameter("walk_blend", _speedSmooth);
                m.SetShaderParameter("body_lean", _bodyLean);
                m.SetShaderParameter("breath_phase", _animTime * 2.2f);
            }
        }

        // Smooth rod pitch & 3-segment flex driven by fishing state.
        float targetPitch = fState switch
        {
            FishingState.Charging => Mathf.Lerp(-0.35f, -1.25f, _fishing?.Charge ?? 0f),
            FishingState.Casting => Mathf.Lerp(-1.20f, 0.15f, 1f - Mathf.Pow(1f - _castWhipTimer, 3f)),
            FishingState.Waiting => -0.18f + Mathf.Sin(_animTime * 2.2f) * 0.02f,
            FishingState.Biting => -0.10f + Mathf.Sin(_animTime * 24f) * 0.08f,
            FishingState.Reeling => -0.45f + Mathf.Sin(_animTime * 9f) * 0.06f,
            FishingState.Reveal => -0.85f,
            _ => -0.88f + Mathf.Sin(_animTime * 1.8f) * 0.02f,
        };

        float targetFlex = fState switch
        {
            FishingState.Charging => -0.14f * (_fishing?.Charge ?? 0f),
            FishingState.Casting => 0.22f * Mathf.Sin(_castWhipTimer * Mathf.Pi),
            FishingState.Waiting => 0.08f,
            FishingState.Biting => 0.34f + Mathf.Sin(_animTime * 28f) * 0.10f,
            FishingState.Reeling => ((_fishing?.IsOverlapping ?? false) ? 0.40f : 0.54f) + Mathf.Sin(_animTime * 32f) * 0.06f,
            _ => 0.06f,
        };

        if (!_hasSkeleton)
        {
            // At idle, rest the rod diagonally up and over the right shoulder (perpendicular to the iso camera)
            // so the full rod silhouette reads sharply like Cinder Vigil; smoothly swings forward when casting.
            float idleYaw = fState == FishingState.Idle ? 2.05f : 0f;
            _rodPivot.Rotation = new Vector3(
                Mathf.Lerp(_rodPivot.Rotation.X, targetPitch, Mathf.Min(1f, dt * 12f)),
                Mathf.Lerp(_rodPivot.Rotation.Y, idleYaw, Mathf.Min(1f, dt * 10f)),
                0f);
        }

        if (fState == FishingState.Reeling)
            _reelCrank.Rotation += new Vector3(dt * ((_fishing?.IsOverlapping ?? false) ? 14f : 6f), 0f, 0f);

        float curFlex = Mathf.Lerp(_rodSeg2.Rotation.X, targetFlex, Mathf.Min(1f, dt * 14f));
        _rodSeg2.Rotation = new Vector3(curFlex * 0.65f, 0f, 0f);
        _rodSeg3.Rotation = new Vector3(curFlex * 1.15f, 0f, 0f);
    }

    private void SyncShaderParams()
    {
        float day = _lighting?.DayFactor ?? 0f;
        float flick = _lighting?.CurrentFireFlicker ?? 1f;
        Vector3 fire = MapQuery.Instance?.NearestFire(GlobalPosition) ?? new Vector3(-3.5f, 1.0f, 4.5f);

        for (int i = 0; i < _charMats.Count; i++)
        {
            var m = _charMats[i];
            m.SetShaderParameter("day_factor", day);
            m.SetShaderParameter("fire_flicker", flick);
            m.SetShaderParameter("fire_pos", fire);
        }
    }

    private void SyncRodColors()
    {
        var rodId = GameSession.Instance?.Profile.EquippedRodId ?? "rod_driftwood";
        if (rodId == _lastRodId) return;
        _lastRodId = rodId;

        (Color col, float emit) = rodId switch
        {
            "rod_cedar" => (new Color("dc9854"), 0.14f),
            "rod_tidecaller" => (new Color("68dcff"), 0.34f),
            _ => (new Color("c9aa7c"), 0.08f),
        };
        foreach (var m in _rodShaftMats)
        {
            m.SetShaderParameter("base_color", col);
            m.SetShaderParameter("emission_boost", emit);
        }
    }

    private void AddRodSegment(Node3D parent, string name, float botR, float topR, float height, Vector3 pos)
    {
        var mat = MakeCharMaterial(new Color("d8bc8a"), 0.25f, rimStrength: 1.15f, clothStyle: 3);
        _rodShaftMats.Add(mat);
        parent.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = topR, BottomRadius = botR, Height = height },
            Position = pos,
            RotationDegrees = new Vector3(90f, 0f, 0f),
            MaterialOverride = mat,
            Layers = GlyphTag.CharLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void AddPart(Node3D parent, string name, Mesh mesh, Vector3 pos, string hex, float emission, float rotXDeg = 0f)
    {
        var mat = MakeCharMaterial(new Color(hex), emission, rimStrength: 1.0f, clothStyle: 3);
        parent.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            RotationDegrees = new Vector3(rotXDeg, 0f, 0f),
            MaterialOverride = mat,
            Layers = GlyphTag.CharLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private ShaderMaterial MakeCharMaterial(Color color, float emission, Texture2D? albedoTex = null, float rimStrength = 0.85f, int clothStyle = 0)
    {
        var mat = new ShaderMaterial { Shader = _charShader };
        mat.SetShaderParameter("base_color", color);
        mat.SetShaderParameter("cloth_style", clothStyle);
        mat.SetShaderParameter("emission_boost", emission);
        mat.SetShaderParameter("rim_strength", rimStrength);
        if (albedoTex != null)
        {
            mat.SetShaderParameter("albedo_tex", albedoTex);
            mat.SetShaderParameter("has_albedo_tex", true);
        }
        _charMats.Add(mat);
        return mat;
    }
}
