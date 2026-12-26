#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Hookt.Core.Content;
using Hookt.Core.Economy;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;
using Hookt.World;

namespace Hookt;

/// <summary>
/// Autoload singleton ("Game") that owns Hookt.Core state (database, profile, RNG),
/// bridges Godot world state (time of day, weather) into StatContext, and handles auto-save/load.
/// </summary>
public partial class GameSession : Node
{
    public const string SavePath = "user://save.json";

    public static GameSession Instance { get; private set; } = null!;

    public GameDatabase Db { get; private set; } = null!;
    public PlayerProfile Profile { get; private set; } = null!;
    public GameSettings Settings { get; private set; } = null!;
    public IRandom Rng { get; private set; } = null!;
    public RegionDef CurrentRegion { get; private set; } = null!;
    public bool HasSavedProfile => FileAccess.FileExists(SavePath);

    public event Action<CatchResult, bool, bool>? CatchRecorded;
    public event Action? ProfileChanged;

    public override void _Ready()
    {
        Instance = this;
        Db = ContentLoader.LoadFromJson(
            ReadText("res://data/fish.json"),
            ReadText("res://data/rods.json"),
            ReadText("res://data/baits.json"),
            ReadText("res://data/mutations.json"),
            ReadText("res://data/regions.json"));

        var errors = ContentValidator.Validate(Db);
        if (errors.Count > 0)
            GD.PushError("[GameSession] Content validation errors:\n" + string.Join("\n", errors));

        Rng = new SeededRandom((int)(Time.GetTicksUsec() & 0x7FFFFFFF));
        CurrentRegion = Db.Regions["region_starter"];
        Settings = GameSettings.Load();
        Profile = LoadOrCreateProfile();
        ParseCliEvent();
    }

    private void ParseCliEvent()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--event=", StringComparison.OrdinalIgnoreCase)) continue;
            string v = arg["--event=".Length..].ToLowerInvariant();
            string? id = v switch
            {
                "aurora" => "evt_aurora",
                "misty" or "mist" => "evt_misty_tide",
                "golden" or "gold" => "evt_golden_tide",
                "storm" => "evt_storm_surge",
                _ => null,
            };
            if (id != null) TriggerEvent(id, lockCli: true);
        }
    }

    public void ApplyAndSaveSettings()
    {
        Settings.ApplyToTree(GetTree());
        Settings.Save();
    }

    public void SetRegion(string regionId)
    {
        if (Db.Regions.TryGetValue(regionId, out var reg))
        {
            CurrentRegion = reg;
            ProfileChanged?.Invoke();
        }
    }

    public void SaveSettingsOnly() => Settings.Save();

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            Save();
    }

    public RodDef CurrentRod => Db.Rods[Profile.EquippedRodId];
    public EnchantDef? CurrentEnchant => Profile.GetRodEnchant(Profile.EquippedRodId);
    public BaitDef? CurrentBait => Profile.EquippedBaitId is not null && Db.Baits.TryGetValue(Profile.EquippedBaitId, out var b) ? b : null;
    public BobberDef CurrentBobber => GearCatalog.FindBobber(Profile.EquippedBobberId);
    public LanternDef CurrentLantern => GearCatalog.FindLantern(Profile.EquippedLanternId);

    public WorldEventDef? ActiveEvent { get; private set; }
    public float EventTimeRemaining { get; private set; }
    private float _nextEventCooldown = 75f;
    private bool _eventLockedByCli;

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.1f, (float)delta);
        if (ActiveEvent != null)
        {
            if (!_eventLockedByCli)
            {
                EventTimeRemaining -= dt;
                if (EventTimeRemaining <= 0f)
                {
                    ActiveEvent = null;
                    EventTimeRemaining = 0f;
                    _nextEventCooldown = 90f + Rng.NextInt(0, 55);
                }
            }
        }
        else if (!_eventLockedByCli)
        {
            _nextEventCooldown -= dt;
            if (_nextEventCooldown <= 0f)
            {
                var picked = WorldEventCatalog.All[Rng.NextInt(0, WorldEventCatalog.All.Count)];
                TriggerEvent(picked.Id);
            }
        }
    }

    public void TriggerEvent(string? eventId, bool lockCli = false)
    {
        var def = WorldEventCatalog.Find(eventId);
        ActiveEvent = def;
        EventTimeRemaining = def?.DurationSeconds ?? 0f;
        _eventLockedByCli = lockCli && def != null;
        if (def != null)
            AudioManager.Instance?.PlaySfx("level_up", volumeDb: -4f, pitchScale: 0.88f);
    }

    private IEnumerable<Modifier> ExtraModifiers()
    {
        if (CurrentEnchant != null)
            foreach (var m in CurrentEnchant.Modifiers) yield return m;
        foreach (var m in CurrentBobber.Modifiers) yield return m;
        foreach (var m in CurrentLantern.Modifiers) yield return m;
        if (ActiveEvent != null)
            foreach (var m in ActiveEvent.Modifiers) yield return m;
    }

    public StatContext CurrentContext(string? zone = null)
    {
        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        var fx = GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;

        var tod = TimeOfDay.Night;
        if (lighting != null)
        {
            float t = lighting.TimeOfDay;
            tod = t switch
            {
                < 0.15f or >= 0.85f => TimeOfDay.Night,
                < 0.35f => TimeOfDay.Dawn,
                < 0.65f => TimeOfDay.Day,
                _ => TimeOfDay.Dusk,
            };
        }

        var weather = (fx?.RainEnabled ?? false) ? Weather.Rain : Weather.Clear;
        return new StatContext(tod, weather, CurrentRegion.Id, zone);
    }

    public double ComputeStat(Stat stat, string? zone = null) =>
        CatchRoller.ComputeRodStat(stat, CurrentRod, CurrentBait, ExtraModifiers(), CurrentContext(zone));

    public CatchResult RollCatch(double castDistance)
    {
        var ctx = CurrentContext();
        double mutChance = 0.08 + (ActiveEvent?.BonusMutationChance ?? 0.0);
        return CatchRoller.Roll(Db, CurrentRegion, castDistance, CurrentRod, CurrentBait, ExtraModifiers(), ctx, Rng, baseMutationChance: mutChance);
    }

    public (CaughtFish Item, bool IsNewSpecies, bool IsNewRecord, int XpGained, int LevelsGained) RecordCatch(CatchResult result, string? zoneName = null)
    {
        bool hadSpecies = Profile.Bestiary.TryGetValue(result.Fish.Id, out var prev);
        bool isNewRecord = !hadSpecies || result.WeightKg > prev!.RecordWeightKg;
        var item = Profile.AddCatch(result, zoneName);
        int xpAmount = PlayerProfile.CalculateCatchXp(result);
        var (xpGained, levelsGained) = Profile.AddXp(xpAmount);
        Profile.ConsumeEquippedBait();
        Save();
        CatchRecorded?.Invoke(result, !hadSpecies, isNewRecord);
        ProfileChanged?.Invoke();
        return (item, !hadSpecies, isNewRecord, xpGained, levelsGained);
    }

    public EnchantDef? EnchantEquippedRod()
    {
        var ench = Profile.EnchantRod(Profile.EquippedRodId, Rng);
        if (ench != null)
        {
            AudioManager.Instance?.PlaySfx("level_up", volumeDb: -2f, pitchScale: 1.1f);
            NotifyAndSave();
        }
        return ench;
    }

    public CaughtFish? AppraiseFish(Guid instanceId)
    {
        var updated = Profile.AppraiseFish(instanceId, Db, CurrentContext(), Rng);
        if (updated != null)
        {
            AudioManager.Instance?.PlaySfx("coin", volumeDb: -2f, pitchScale: 1.15f);
            NotifyAndSave();
        }
        return updated;
    }

    public (bool Claimed, int Coins, int Xp, int LevelsGained) ClaimQuest(string questId)
    {
        var res = Profile.ClaimQuest(questId);
        if (res.Claimed)
        {
            AudioManager.Instance?.PlaySfx(res.LevelsGained > 0 ? "level_up" : "coin", volumeDb: -1f);
            NotifyAndSave();
        }
        return res;
    }

    public void SetTrackedQuest(string? questId)
    {
        Profile.TrackedQuestId = questId;
        NotifyAndSave();
    }

    public int SellFish(Guid instanceId)
    {
        int earned = Profile.SellFish(instanceId);
        if (earned > 0)
        {
            AudioManager.Instance?.PlaySfx("coin", volumeDb: -3f);
            NotifyAndSave();
        }
        return earned;
    }

    public int SellAllUnlocked()
    {
        int earned = Profile.SellAllUnlocked();
        if (earned > 0)
        {
            AudioManager.Instance?.PlaySfx("coin", volumeDb: -2f);
            NotifyAndSave();
        }
        return earned;
    }

    public bool ToggleLock(Guid instanceId)
    {
        bool ok = Profile.ToggleLock(instanceId);
        if (ok) NotifyAndSave();
        return ok;
    }

    public bool BuyRod(string rodId)
    {
        if (!Db.Rods.TryGetValue(rodId, out var rod)) return false;
        if (!Profile.BuyRod(rod)) return false;
        Profile.EquipRod(rod.Id);
        AudioManager.Instance?.PlaySfx("coin", volumeDb: -2f, pitchScale: 1.08f);
        NotifyAndSave();
        return true;
    }

    public bool EquipRod(string rodId)
    {
        if (!Profile.EquipRod(rodId)) return false;
        NotifyAndSave();
        return true;
    }

    public bool BuyBait(string baitId)
    {
        if (!Db.Baits.TryGetValue(baitId, out var bait)) return false;
        if (!Profile.BuyBait(bait)) return false;
        if (Profile.EquippedBaitId is null) Profile.EquipBait(bait.Id);
        AudioManager.Instance?.PlaySfx("coin", volumeDb: -4f, pitchScale: 1.05f);
        NotifyAndSave();
        return true;
    }

    public bool EquipBait(string? baitId)
    {
        if (!Profile.EquipBait(baitId)) return false;
        NotifyAndSave();
        return true;
    }

    public bool BuyBobber(string bobberId)
    {
        var b = GearCatalog.FindBobber(bobberId);
        if (!Profile.BuyBobber(b)) return false;
        Profile.EquipBobber(b.Id);
        AudioManager.Instance?.PlaySfx("coin", volumeDb: -2f, pitchScale: 1.08f);
        NotifyAndSave();
        return true;
    }

    public bool EquipBobber(string bobberId)
    {
        if (!Profile.EquipBobber(bobberId)) return false;
        NotifyAndSave();
        return true;
    }

    public bool BuyLantern(string lanternId)
    {
        var l = GearCatalog.FindLantern(lanternId);
        if (!Profile.BuyLantern(l)) return false;
        Profile.EquipLantern(l.Id);
        AudioManager.Instance?.PlaySfx("coin", volumeDb: -2f, pitchScale: 1.08f);
        NotifyAndSave();
        return true;
    }

    public bool EquipLantern(string lanternId)
    {
        if (!Profile.EquipLantern(lanternId)) return false;
        NotifyAndSave();
        return true;
    }

    public void Save()
    {
        try
        {
            using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
            f?.StoreString(Profile.ToJson());
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[GameSession] Failed to save: {ex.Message}");
        }
    }

    private PlayerProfile LoadOrCreateProfile()
    {
        if (FileAccess.FileExists(SavePath))
        {
            try
            {
                using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
                var loaded = PlayerProfile.FromJson(f.GetAsText());
                if (Db.Rods.ContainsKey(loaded.EquippedRodId))
                    return loaded;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[GameSession] Save load failed, starting fresh: {ex.Message}");
            }
        }
        return new PlayerProfile("rod_driftwood", startingCoins: 0);
    }

    private void NotifyAndSave()
    {
        Save();
        ProfileChanged?.Invoke();
    }

    private static string ReadText(string resPath)
    {
        using var f = FileAccess.Open(resPath, FileAccess.ModeFlags.Read);
        return f.GetAsText();
    }
}
