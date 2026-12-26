#nullable enable
using System;
using Godot;
using Hookt.Core.Content;
using Hookt.Core.Fishing;
using Hookt.Core.Stats;
using Hookt.Render;
using Hookt.World;

namespace Hookt.Gameplay;

public enum FishingState { Idle, Charging, Casting, Waiting, Biting, Reeling, Reveal }

/// <summary>
/// Full fishing loop controller: aim on water, hold-to-charge cast, bobber arc,
/// bite wait & hook window, Fisch-style hold-LMB reel minigame, and catch reveal.
/// </summary>
public partial class FishingController : Node3D
{
    public FishingState State { get; private set; } = FishingState.Idle;
    public bool CanCastNow { get; private set; }
    public float Charge { get; private set; }
    public string ProjectedZone =>
        MapQuery.Instance?.GetZoneAt(_castTarget.X, _castTarget.Z)
        ?? (Charge >= 0.6f ? "DEEP" : "SHALLOWS");

    // Reel minigame state (read by FishingHud)
    public float BarPos { get; private set; } = 0.35f;
    public float BarWidth { get; private set; } = 0.24f;
    public float FishPos { get; private set; } = 0.5f;
    public float FishVelocity => _fishVel;
    public float Progress { get; private set; } = 0.25f;
    public bool IsOverlapping => Mathf.Abs(FishPos - BarPos) <= BarWidth * 0.5f;

    // Reveal / status feedback
    public CatchResult? ActiveCatch { get; private set; }
    public bool LastIsNewSpecies { get; private set; }
    public bool LastIsNewRecord { get; private set; }
    public int LastXpGained { get; private set; }
    public int LastLevelsGained { get; private set; }
    public string StatusToast { get; private set; } = "";
    private float _toastTimer;

    private PlayerController? _player;
    private AsciiView? _view;
    private IsoCamera? _iso;
    private FreeGlyphFx? _fx;
    private UI.MenuOverlay? _menu;
    private UI.QuestBookOverlay? _quests;
    private UI.DialogueOverlay? _dialogue;
    private UI.TitlePauseOverlay? _titlePause;

    // 3D FX visuals on GlyphTag.FxLayer
    private const int AimGlyphCount = 11; // 10 ring glyphs + 1 center '+' glyph
    private MultiMeshInstance3D _aimMarker = null!;
    private MultiMesh _aimMm = null!;
    private Node3D _bobber = null!;
    private StandardMaterial3D _bobberTopMat = null!;
    private StandardMaterial3D _bobberBotMat = null!;
    private string _lastBobberId = "";
    private Node3D _fishShadow = null!;
    private Node3D _fishShadowTail = null!;
    private float _shadowAngle;
    private float _shadowDist = 2.6f;
    private ImmediateMesh _lineMesh = null!;
    private MeshInstance3D _lineNode = null!;
    private StandardMaterial3D _lineMat = null!;
    private float _reelRippleCooldown;
    private float _reelTickCooldown;

    // Cast / bite internals
    private Vector3 _castStart, _castTarget, _bobberPos;
    private float _castElapsed, _castDuration = 0.45f;
    private float _normalizedCastDist;
    private float _waitTimer, _nextNibble, _biteWindow, _revealTimer;
    private float _bobPhase;

    // Reel internals
    private float _barVel;
    private float _fishTarget = 0.5f;
    private float _fishRetargetTimer;
    private float _fishVel;
    private bool _chargeRising = true;
    private readonly Random _rng = new();

    public override void _Ready()
    {
        AddToGroup("fishing_controller");
        BuildVisuals();
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.05f, (float)delta);
        _bobPhase += dt;
        if (_toastTimer > 0f)
        {
            _toastTimer -= dt;
            if (_toastTimer <= 0f) StatusToast = "";
        }

        _player ??= GetTree().GetFirstNodeInGroup("player") as PlayerController;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as AsciiView;
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        _fx ??= GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;
        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as UI.MenuOverlay;
        _quests ??= GetTree().GetFirstNodeInGroup("quest_book_overlay") as UI.QuestBookOverlay;
        _dialogue ??= GetTree().GetFirstNodeInGroup("dialogue_overlay") as UI.DialogueOverlay;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as UI.TitlePauseOverlay;
        if (_player == null || _view == null) return;
        if ((_titlePause?.IsBlockingGameplay ?? false) || (_quests?.IsOpen ?? false) || (_dialogue?.IsOpen ?? false))
        {
            _aimMarker.Visible = false;
            return;
        }
        if (_player.IsInBoat)
        {
            if (State != FishingState.Idle) CancelToIdle();
            CanCastNow = false;
            _aimMarker.Visible = false;
            return;
        }

        UpdateAimAndCanCast();
        SyncBobberVisual();

        switch (State)
        {
            case FishingState.Idle:
                _player.MovementLocked = false;
                _bobber.Visible = false;
                _fishShadow.Visible = false;
                _lineNode.Visible = false;
                break;

            case FishingState.Charging:
                _player.MovementLocked = true;
                UpdateCharge(dt);
                break;

            case FishingState.Casting:
                UpdateCasting(dt);
                break;

            case FishingState.Waiting:
                UpdateWaiting(dt);
                break;

            case FishingState.Biting:
                UpdateBiting(dt);
                break;

            case FishingState.Reeling:
                UpdateReeling(dt);
                break;

            case FishingState.Reveal:
                _player.MovementLocked = false;
                _bobber.Visible = false;
                _lineNode.Visible = false;
                _revealTimer -= dt;
                if (_revealTimer <= 0f) State = FishingState.Idle;
                break;
        }

        if (_bobber.Visible)
        {
            _bobber.GlobalPosition = _bobberPos;
            UpdateLineMesh();
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if ((_menu?.IsOpen ?? false) || (_quests?.IsOpen ?? false) || (_dialogue?.IsOpen ?? false) || (_titlePause?.IsBlockingGameplay ?? false)) return;
        if (_player?.IsInBoat ?? false) return;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                if (OnLeftPressed(mb.Position))
                    GetViewport().SetInputAsHandled();
            }
            else
            {
                OnLeftReleased();
            }
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (State is FishingState.Charging or FishingState.Waiting or FishingState.Biting)
                CancelToIdle();
        }
    }

    private bool OnLeftPressed(Vector2 screenPos)
    {
        if (State == FishingState.Reveal)
        {
            State = FishingState.Idle;
            return true;
        }
        if (State == FishingState.Idle)
        {
            if (!CanCastNow || !IsWaterClick(screenPos))
                return false;
            State = FishingState.Charging;
            Charge = 0.08f;
            _chargeRising = true;
            StatusToast = "";
            return true;
        }
        else if (State == FishingState.Waiting)
        {
            ShowToast("Reeled in too early.");
            CancelToIdle();
            return true;
        }
        else if (State == FishingState.Biting)
        {
            StartReeling();
            return true;
        }
        return false;
    }

    private bool IsWaterClick(Vector2 screenPos)
    {
        if (_view == null) return false;
        if (!_view.ScreenToWorld(screenPos, out Vector3 hit, out bool hitLand)) return false;
        if (hitLand || !IslandGeometry.IsOverWater(hit.X, hit.Z)) return false;

        // Don't cast when clicking a moored Rowboat or nearby NPC; let PlayerController handle it.
        foreach (Node n in GetTree().GetNodesInGroup("boats"))
            if (n is BoatController boat && !boat.IsPlayerAboard
                && new Vector2(hit.X - boat.GlobalPosition.X, hit.Z - boat.GlobalPosition.Z).Length() <= 2.9f)
                return false;

        foreach (Node n in GetTree().GetNodesInGroup("npcs"))
            if (n is NpcProp npc
                && new Vector2(hit.X - npc.GlobalPosition.X, hit.Z - npc.GlobalPosition.Z).Length() <= 1.9f)
                return false;

        return true;
    }

    private void OnLeftReleased()
    {
        if (State == FishingState.Charging)
            LaunchCast();
    }

    private void UpdateAimAndCanCast()
    {
        bool nearWater = IslandGeometry.IsNearWater(_player!.GlobalPosition.X, _player.GlobalPosition.Z);
        Vector2 mouse = _view!.GetLocalMousePosition();
        bool overWater = State == FishingState.Charging
            ? (_view.ScreenToWaterPlane(mouse, IslandGeometry.WaterY, out var waterHit) && IslandGeometry.IsOverWater(waterHit.X, waterHit.Z))
            : (_view.ScreenToWorld(mouse, out waterHit, out bool hitLand) && !hitLand && IslandGeometry.IsOverWater(waterHit.X, waterHit.Z) && !IsHoveringInteractable(waterHit));

        CanCastNow = nearWater && overWater && State == FishingState.Idle;

        if (State is FishingState.Idle or FishingState.Charging && nearWater && overWater)
        {
            Vector3 from = new(_player.GlobalPosition.X, IslandGeometry.WaterY, _player.GlobalPosition.Z);
            Vector3 dir = waterHit - from;
            dir.Y = 0f;
            float maxDist = 11.5f * (float)GameSession.Instance.ComputeStat(Stat.CastDistance);
            float dist = State == FishingState.Charging
                ? Mathf.Lerp(2.5f, maxDist, Charge)
                : Mathf.Clamp(dir.Length(), 2.5f, maxDist);

            Vector3 clamped = dir.LengthSquared() > 0.01f
                ? from + dir.Normalized() * dist
                : from + _player.FacingDir * dist;

            _castTarget = clamped;
            _aimMarker.Visible = true;
            UpdateAimReticle(clamped);
            if (State == FishingState.Charging)
                _player.FacePoint(clamped);
        }
        else
        {
            _aimMarker.Visible = false;
        }
    }

    private bool IsHoveringInteractable(Vector3 hit)
    {
        foreach (Node n in GetTree().GetNodesInGroup("boats"))
            if (n is BoatController boat && !boat.IsPlayerAboard
                && new Vector2(hit.X - boat.GlobalPosition.X, hit.Z - boat.GlobalPosition.Z).Length() <= 2.9f)
                return true;
        foreach (Node n in GetTree().GetNodesInGroup("npcs"))
            if (n is NpcProp npc
                && new Vector2(hit.X - npc.GlobalPosition.X, hit.Z - npc.GlobalPosition.Z).Length() <= 1.9f)
                return true;
        return false;
    }

    private void UpdateCharge(float dt)
    {
        float speed = 1.15f;
        Charge += (_chargeRising ? speed : -speed) * dt;
        if (Charge >= 1f) { Charge = 1f; _chargeRising = false; }
        else if (Charge <= 0.08f) { Charge = 0.08f; _chargeRising = true; }
    }

    private void LaunchCast()
    {
        _aimMarker.Visible = false;
        _castStart = _player!.RodTipWorldPos;
        _normalizedCastDist = Charge;
        _castElapsed = 0f;
        _castDuration = Mathf.Lerp(0.32f, 0.55f, Charge);
        _bobberPos = _castStart;
        _bobber.Visible = true;
        _lineNode.Visible = true;
        AudioManager.Instance?.PlaySfx("cast", volumeDb: -2f, pitchScale: Mathf.Lerp(0.92f, 1.12f, Charge));
        State = FishingState.Casting;
    }

    private void UpdateCasting(float dt)
    {
        _castElapsed += dt;
        float t = Mathf.Clamp(_castElapsed / _castDuration, 0f, 1f);
        float ease = 1f - Mathf.Pow(1f - t, 1.35f);
        Vector3 p = _castStart.Lerp(_castTarget, ease);
        p.Y += Mathf.Sin(t * Mathf.Pi) * Mathf.Lerp(1.6f, 3.6f, _normalizedCastDist);
        _bobberPos = p;

        if (t >= 1f)
        {
            _fx?.SpawnWaterSplash(_castTarget, intensity: 1.0f);
            AudioManager.Instance?.PlaySfx("splash", volumeDb: -1f, pitchScale: 0.95f + (float)_rng.NextDouble() * 0.12f);
            double biteSpeed = Math.Max(0.25, GameSession.Instance.ComputeStat(Stat.BiteSpeed));
            _waitTimer = (float)((1.8 + _rng.NextDouble() * 2.8) / biteSpeed);
            _nextNibble = _waitTimer * 0.45f;
            _shadowAngle = (float)_rng.NextDouble() * Mathf.Tau;
            _shadowDist = 2.4f + (float)_rng.NextDouble() * 1.0f;
            State = FishingState.Waiting;
        }
    }

    private void UpdateWaiting(float dt)
    {
        _waitTimer -= dt;
        float bob = Mathf.Sin(_bobPhase * 3.8f) * 0.06f;

        if (_waitTimer <= _nextNibble && _nextNibble > 0.4f)
        {
            bob -= 0.16f;
            _shadowDist = 0.55f;
            _fx?.SpawnWaterSplash(_castTarget, intensity: 0.65f);
            AudioManager.Instance?.PlaySfx("nibble", volumeDb: -3f, pitchScale: 0.92f + (float)_rng.NextDouble() * 0.16f);
            _nextNibble = -1f;
        }
        _bobberPos = new Vector3(_castTarget.X, IslandGeometry.WaterY + 0.08f + bob, _castTarget.Z);
        UpdateFishShadow(dt, biting: false);

        if (_waitTimer <= 0f)
        {
            ActiveCatch = GameSession.Instance.RollCatch(_normalizedCastDist);
            _biteWindow = 1.45f;
            _fx?.SpawnWaterSplash(_castTarget, intensity: 1.35f);
            AudioManager.Instance?.PlaySfx("bite", volumeDb: 0f);
            _iso?.AddShake(0.18f, 0.24f);
            State = FishingState.Biting;
        }
    }

    private void UpdateBiting(float dt)
    {
        _biteWindow -= dt;
        float dip = -0.18f + Mathf.Sin(_bobPhase * 28f) * 0.10f;
        _bobberPos = new Vector3(
            _castTarget.X + Mathf.Sin(_bobPhase * 22f) * 0.08f,
            IslandGeometry.WaterY + 0.05f + dip,
            _castTarget.Z);
        UpdateFishShadow(dt, biting: true);

        if (_biteWindow <= 0f)
        {
            ShowToast("Missed the bite!");
            CancelToIdle();
        }
    }

    private void StartReeling()
    {
        double control = GameSession.Instance.ComputeStat(Stat.Control);
        BarWidth = Mathf.Clamp((float)control, 0.14f, 0.55f);
        BarPos = 0.5f;
        _barVel = 0f;
        FishPos = 0.5f;
        _fishTarget = 0.5f;
        _fishVel = 0f;
        _fishRetargetTimer = 0.2f;
        Progress = 0.28f;
        _reelRippleCooldown = 0.1f;
        _reelTickCooldown = 0.12f;
        _iso?.AddShake(0.12f, 0.15f);
        _fx?.SpawnWaterSplash(_castTarget, intensity: 1.15f);
        AudioManager.Instance?.PlaySfx("hook", volumeDb: -1f);
        _fishShadow.Visible = false;
        State = FishingState.Reeling;
    }

    private void UpdateReeling(float dt)
    {
        var fish = ActiveCatch!.Fish;
        var beh = fish.Behavior;
        double resilience = Math.Max(0.0, GameSession.Instance.ComputeStat(Stat.Resilience));
        // Higher rod resilience slows and calms the fish's erratic movements.
        float damp = 1f / (1f + (float)resilience * 0.015f);

        // Player catch bar physics: hold LMB pushes right, release falls left.
        bool holding = Input.IsMouseButtonPressed(MouseButton.Left);
        float accel = holding ? 2.65f : -2.45f;
        _barVel = Mathf.Clamp(_barVel + accel * dt, -1.35f, 1.35f);
        BarPos += _barVel * dt;

        float half = BarWidth * 0.5f;
        if (BarPos < half) { BarPos = half; _barVel = Mathf.Max(0f, -_barVel * 0.25f); }
        else if (BarPos > 1f - half) { BarPos = 1f - half; _barVel = Mathf.Min(0f, -_barVel * 0.25f); }

        // Fish marker AI driven by FishBehaviorType.
        _fishRetargetTimer -= dt;
        if (_fishRetargetTimer <= 0f)
        {
            float range = beh.Type switch
            {
                FishBehaviorType.Steady => 0.25f,
                FishBehaviorType.Heavy => 0.35f,
                FishBehaviorType.Darting => 0.72f,
                FishBehaviorType.Erratic => 0.85f,
                _ => 0.4f,
            };
            float deltaTarget = ((float)_rng.NextDouble() * 2f - 1f) * range;
            _fishTarget = Mathf.Clamp(FishPos + deltaTarget, 0.06f, 0.94f);
            float baseWait = beh.Type switch
            {
                FishBehaviorType.Steady => 1.15f,
                FishBehaviorType.Heavy => 1.30f,
                FishBehaviorType.Darting => 0.55f,
                FishBehaviorType.Erratic => 0.38f,
                _ => 0.8f,
            };
            _fishRetargetTimer = Mathf.Max(0.22f, baseWait * (1.25f - (float)beh.Erratic * 0.6f) / damp);
        }

        float maxFishSpeed = (0.35f + (float)beh.Speed * 0.95f) * damp;
        float desiredVel = Mathf.Clamp((_fishTarget - FishPos) * 4.5f, -maxFishSpeed, maxFishSpeed);
        _fishVel = Mathf.Lerp(_fishVel, desiredVel, Mathf.Min(1f, dt * (beh.Type == FishBehaviorType.Heavy ? 3.5f : 8.0f)));
        FishPos = Mathf.Clamp(FishPos + _fishVel * dt, 0.04f, 0.96f);

        // Progress fills while overlapping, drains gently when outside.
        float fillRate = 0.28f;
        float drainRate = 0.16f + (float)beh.Strength * 0.012f * damp;
        Progress = Mathf.Clamp(Progress + (IsOverlapping ? fillRate : -drainRate) * dt, 0f, 1f);

        // Bobber pulls toward the player as Progress increases, with tug jitter.
        Vector3 shoreTarget = _player!.GlobalPosition + _player.FacingDir * 1.4f;
        shoreTarget.Y = IslandGeometry.WaterY + 0.05f;
        Vector3 tugPos = _castTarget.Lerp(shoreTarget, Progress * 0.75f);
        tugPos.X += Mathf.Sin(_bobPhase * 20f) * 0.14f;
        tugPos.Z += Mathf.Cos(_bobPhase * 17f) * 0.14f;
        tugPos.Y = IslandGeometry.WaterY + 0.04f + Mathf.Sin(_bobPhase * 26f) * 0.08f;
        _bobberPos = tugPos;

        _reelRippleCooldown -= dt;
        if (_reelRippleCooldown <= 0f)
        {
            _fx?.SpawnWaterSplash(tugPos, intensity: 0.7f);
            _reelRippleCooldown = 0.34f;
        }

        _reelTickCooldown -= dt;
        if (_reelTickCooldown <= 0f)
        {
            float pitch = IsOverlapping ? 0.95f + Progress * 0.35f : 0.72f;
            AudioManager.Instance?.PlaySfx("reel_tick", volumeDb: IsOverlapping ? -8f : -12f, pitchScale: pitch);
            _reelTickCooldown = IsOverlapping ? 0.13f : 0.24f;
        }

        if (Progress >= 1f)
        {
            var (_, isNew, isRec, xpGained, levelsGained) = GameSession.Instance.RecordCatch(ActiveCatch, ProjectedZone);
            LastIsNewSpecies = isNew;
            LastIsNewRecord = isRec;
            LastXpGained = xpGained;
            LastLevelsGained = levelsGained;
            _revealTimer = 3.6f;
            _iso?.AddShake(0.22f, 0.28f);
            _fx?.SpawnWaterSplash(tugPos, intensity: 1.5f);

            string catchClip = ActiveCatch.Fish.Rarity switch
            {
                Rarity.Legendary => "catch_legendary",
                Rarity.Epic => "catch_epic",
                Rarity.Rare => "catch_rare",
                Rarity.Uncommon => "catch_uncommon",
                _ => (isNew || ActiveCatch.Mutation != null) ? "catch_rare" : "catch",
            };
            AudioManager.Instance?.PlaySfx(catchClip, volumeDb: -1f);
            if (levelsGained > 0)
            {
                AudioManager.Instance?.PlaySfx("level_up", volumeDb: -2f);
                ShowToast($"★ LEVEL UP! Reached Level {GameSession.Instance.Profile.Level} ★");
            }
            State = FishingState.Reveal;
        }
        else if (Progress <= 0f)
        {
            _iso?.AddShake(0.15f, 0.20f);
            AudioManager.Instance?.PlaySfx("escape", volumeDb: -2f);
            ShowToast($"{fish.Name} escaped!");
            CancelToIdle();
        }
    }

    private void CancelToIdle()
    {
        State = FishingState.Idle;
        ActiveCatch = null;
        _bobber.Visible = false;
        _fishShadow.Visible = false;
        _lineNode.Visible = false;
        if (_player != null) _player.MovementLocked = false;
    }

    private void UpdateFishShadow(float dt, bool biting)
    {
        _fishShadow.Visible = true;
        float targetDist = biting ? 0.16f : Mathf.Clamp(_waitTimer * 0.65f + 0.35f, 0.35f, 2.8f);
        _shadowDist = Mathf.Lerp(_shadowDist, targetDist, Mathf.Min(1f, dt * (biting ? 9.0f : 2.4f)));
        _shadowAngle += dt * (biting ? 4.8f : 0.95f);

        Vector3 offset = new(Mathf.Cos(_shadowAngle) * _shadowDist, 0f, Mathf.Sin(_shadowAngle) * _shadowDist);
        Vector3 pos = new(_castTarget.X + offset.X, IslandGeometry.WaterY + 0.025f, _castTarget.Z + offset.Z);
        _fishShadow.Position = pos;

        // Orient fish nose toward the bobber when biting, or gently along its circling approach.
        Vector3 toBobber = new Vector3(-offset.X, 0f, -offset.Z);
        Vector3 tangent = new Vector3(-Mathf.Sin(_shadowAngle), 0f, Mathf.Cos(_shadowAngle));
        Vector3 swimDir = (biting ? toBobber : (tangent * 0.65f + toBobber.Normalized() * 0.35f)).Normalized();
        if (swimDir.LengthSquared() > 0.001f)
            _fishShadow.Rotation = new Vector3(0f, Mathf.Atan2(swimDir.X, swimDir.Z), 0f);

        float tailSpeed = biting ? 26f : 9f;
        _fishShadowTail.Rotation = new Vector3(0f, Mathf.Sin(_bobPhase * tailSpeed) * (biting ? 0.55f : 0.28f), 0f);
    }

    private void ShowToast(string msg)
    {
        StatusToast = msg;
        _toastTimer = 2.2f;
    }

    private void BuildVisuals()
    {
        // ASCII water aim reticle (rotating ring of '~'/'-' glyphs + center '+' on FX layer).
        var aimMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/fx_glyph.gdshader") };
        aimMat.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        _aimMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.32f, 0.46f), Material = aimMat },
            InstanceCount = AimGlyphCount,
        };
        _aimMarker = new MultiMeshInstance3D
        {
            Name = "AimMarker",
            Multimesh = _aimMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_aimMarker);

        // Dark underwater fish shadow approaching the bobber during Waiting & Biting.
        _fishShadow = new Node3D { Name = "FishShadow", Visible = false };
        var shadowMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.06f, 0.14f, 0.20f, 0.72f),
            NoDepthTest = false,
        };
        _fishShadow.AddChild(new MeshInstance3D
        {
            Name = "Body",
            Mesh = new SphereMesh { Radius = 0.22f, Height = 0.72f, RadialSegments = 10, Rings = 5 },
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Scale = new Vector3(0.85f, 1.0f, 0.20f),
            MaterialOverride = shadowMat,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _fishShadowTail = new Node3D { Name = "TailPivot", Position = new Vector3(0f, 0f, -0.34f) };
        _fishShadowTail.AddChild(new MeshInstance3D
        {
            Name = "Tail",
            Mesh = new PrismMesh { Size = new Vector3(0.32f, 0.34f, 0.05f) },
            Position = new Vector3(0f, 0f, -0.14f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            MaterialOverride = shadowMat,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _fishShadow.AddChild(_fishShadowTail);
        AddChild(_fishShadow);

        // Customizable bobber on FX layer (tinted dynamically by GameSession.CurrentBobber).
        _bobber = new Node3D { Name = "Bobber", Visible = false };
        _bobberTopMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("ff5544"),
        };
        _bobberBotMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("f4f6ff"),
        };
        var top = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f },
            Position = new Vector3(0f, 0.08f, 0f),
            MaterialOverride = _bobberTopMat,
            Layers = GlyphTag.FxLayer,
        };
        var bot = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f },
            Position = new Vector3(0f, -0.05f, 0f),
            MaterialOverride = _bobberBotMat,
            Layers = GlyphTag.FxLayer,
        };
        _bobber.AddChild(top);
        _bobber.AddChild(bot);
        AddChild(_bobber);

        // Dynamic fishing line (ImmediateMesh on FX layer).
        _lineMesh = new ImmediateMesh();
        _lineMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("dce8ff"),
        };
        _lineNode = new MeshInstance3D
        {
            Name = "FishingLine",
            Mesh = _lineMesh,
            MaterialOverride = _lineMat,
            Layers = GlyphTag.FxLayer,
            Visible = false,
        };
        AddChild(_lineNode);
    }

    private void UpdateAimReticle(Vector3 center)
    {
        bool charging = State == FishingState.Charging;
        string zone = ProjectedZone;
        Color col = charging
            ? (zone == "DEEP" ? new Color("7ce8ff", 0.95f) : zone == "COVE" ? new Color("64f0d8", 0.95f) : new Color("8be0a4", 0.92f))
            : new Color("7ce8ff", 0.75f);

        float rotSpeed = charging ? 1.8f : 0.7f;
        float radius = (charging ? Mathf.Lerp(0.46f, 0.68f, Charge) : 0.56f) + Mathf.Sin(_bobPhase * 5.0f) * 0.04f;
        float y = MapQuery.WaterY + 0.06f;
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));

        // 10 ASCII glyphs arranged around the cast target ring.
        const int ringCount = AimGlyphCount - 1;
        for (int i = 0; i < ringCount; i++)
        {
            float a = (i / (float)ringCount) * Mathf.Tau + _bobPhase * rotSpeed;
            var pos = new Vector3(center.X + Mathf.Cos(a) * radius, y, center.Z + Mathf.Sin(a) * radius);
            _aimMm.SetInstanceTransform(i, new Transform3D(flat, pos));
            _aimMm.SetInstanceColor(i, col);
            // Row 3 (water): col 4='~', col 3='-'
            _aimMm.SetInstanceCustomData(i, new Color(i % 2 == 0 ? 4f : 3f, 3f, 0f, 0f));
        }

        // Center '+' glyph (row 0: " .:-=+*xoO0#M&@$" -> col 5 = '+').
        float centerScale = 0.95f + Mathf.Sin(_bobPhase * 7.0f) * 0.12f;
        _aimMm.SetInstanceTransform(ringCount, new Transform3D(flat.Scaled(Vector3.One * centerScale), new Vector3(center.X, y + 0.01f, center.Z)));
        _aimMm.SetInstanceColor(ringCount, new Color(col.R, col.G, col.B, 1.0f));
        _aimMm.SetInstanceCustomData(ringCount, new Color(5f, 0f, 0f, 0f));
    }

    private void UpdateLineMesh()
    {
        _lineMesh.ClearSurfaces();
        _lineMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        Vector3 a = _player!.RodTipWorldPos;
        Vector3 b = _bobberPos;
        bool tense = State is FishingState.Reeling or FishingState.Biting;
        float sag = tense ? 0.04f : 0.45f;
        float vib = State == FishingState.Reeling ? (IsOverlapping ? 0.025f : 0.06f) : 0f;

        if (State == FishingState.Reeling)
            _lineMat.AlbedoColor = IsOverlapping ? new Color("9ff7ff") : new Color("ff9e64");
        else if (State == FishingState.Biting)
            _lineMat.AlbedoColor = new Color("ffd166");
        else
            _lineMat.AlbedoColor = new Color("dce8ff");

        const int segs = 12;
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            Vector3 p = a.Lerp(b, t);
            float arch = Mathf.Sin(t * Mathf.Pi);
            p.Y -= arch * sag;
            if (vib > 0f && i > 0 && i < segs)
            {
                float jitter = Mathf.Sin(_bobPhase * 52f + i * 1.9f) * vib * arch;
                p.X += jitter;
                p.Z -= jitter;
            }
            _lineMesh.SurfaceAddVertex(p);
        }
        _lineMesh.SurfaceEnd();
    }

    private void SyncBobberVisual()
    {
        var bobber = GameSession.Instance?.CurrentBobber;
        if (bobber == null || bobber.Id == _lastBobberId) return;
        _lastBobberId = bobber.Id;
        _bobberTopMat.AlbedoColor = new Color(bobber.PrimaryHex);
        _bobberBotMat.AlbedoColor = new Color(bobber.AccentHex);
    }
}
