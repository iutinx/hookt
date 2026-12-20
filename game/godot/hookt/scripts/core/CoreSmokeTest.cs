using Godot;
using Hookt.Core.Stats;

namespace Hookt;

/// <summary>Attach to any node: prints a stat calculation from Hookt.Core on start.</summary>
public partial class CoreSmokeTest : Node
{
    public override void _Ready()
    {
        Modifier[] mods =
        [
            new(Stat.Luck, ModifierType.Flat, 10),
            new(Stat.Luck, ModifierType.Increased, 50),
        ];
        // (10 + 10) * 1.5 = 30
        GD.Print($"[Hookt.Core] Luck = {StatCalculator.Compute(Stat.Luck, 10, mods)}");
    }
}
