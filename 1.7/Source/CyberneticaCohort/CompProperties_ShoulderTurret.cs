using RimWorld;
using Verse;

namespace CyberneticaCohort;

public class CompProperties_ShoulderTurret : CompProperties_TurretGun
{
    /// <summary>
    /// Seconds between picking a target and firing, like a turret building's warm-up. The turret gun's own verb must keep
    /// warmupTime at 0: a verb warm-up on a pawn caster would put the whole mech into a warm-up stance.
    /// </summary>
    public float warmupTime;

    /// <summary>
    /// Optional mote spawned on every shot, turned towards the target (its texture should point up).
    /// </summary>
    public ThingDef muzzleFlashMote;

    /// <summary>
    /// How far in front of the mech's centre, towards the target, the muzzle flash appears.
    /// </summary>
    public float muzzleFlashOffset = 1f;

    public CompProperties_ShoulderTurret()
    {
        compClass = typeof(CompShoulderTurret);
    }
}
