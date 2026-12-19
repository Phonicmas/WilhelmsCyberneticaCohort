using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace CyberneticaCohort;

/// <summary>
/// A mech-mounted turret. Vanilla's CompTurretGun already fires on its own, also while the mech is in melee. This adds a
/// warm-up, a target the player can set, and range rings. The minimum range is the turret gun verb's minRange, which the
/// automatic target search and CanHitTarget both respect.
/// </summary>
[StaticConstructorOnStartup]
public class CompShoulderTurret : CompTurretGun
{
    private const int StartShootIntervalTicks = 10;

    private static readonly Texture2D SetTargetIcon = ContentFinder<Texture2D>.Get("UI/Commands/Attack");
    private static readonly Texture2D ClearTargetIcon = ContentFinder<Texture2D>.Get("UI/Commands/Halt");
    private static readonly Texture2D FireAtWillIcon = ContentFinder<Texture2D>.Get("UI/Gizmos/ToggleTurret");

    private LocalTargetInfo forcedTarget = LocalTargetInfo.Invalid;

    //The base class keeps its fire-at-will flag private, so this comp has its own (and its own toggle).
    private bool fireAtWill = true;

    private int lastFlashTick = -1;

    public CompProperties_ShoulderTurret TurretProps => (CompProperties_ShoulderTurret)props;

    public LocalTargetInfo ForcedTarget => forcedTarget;

    private bool PlayerControlled => parent is Pawn { IsColonyMechPlayerControlled: true };

    //Vanilla's CanShoot without the fire-at-will check, which here only stops automatic targeting.
    private bool CanFire
    {
        get
        {
            if (!parent.Spawned)
            {
                return false;
            }

            if (parent is Pawn pawn && (pawn.Downed || pawn.Dead || !pawn.Awake() || pawn.stances.stunner.Stunned || TurretDestroyed))
            {
                return false;
            }

            var dormant = parent.TryGetComp<CompCanBeDormant>();
            return dormant == null || dormant.Awake;
        }
    }

    public override void CompTick()
    {
        TickTurret();
        TryMuzzleFlash();
    }

    //The turret isn't drawn on the mech, so the flash appears a set distance from its centre towards the target.
    private void TryMuzzleFlash()
    {
        var moteDef = TurretProps.muzzleFlashMote;
        var shotTick = AttackVerb.LastShotTick;
        if (moteDef == null || shotTick != Find.TickManager.TicksGame || shotTick == lastFlashTick || !parent.Spawned)
        {
            return;
        }

        lastFlashTick = shotTick;
        if (!currentTarget.IsValid)
        {
            return;
        }

        var angle = (currentTarget.CenterVector3 - parent.DrawPos).AngleFlat();
        var position = parent.DrawPos + Vector3.forward.RotatedBy(angle) * TurretProps.muzzleFlashOffset;
        var cell = position.ToIntVec3();
        if (!cell.InBounds(parent.Map) || !position.ShouldSpawnMotesAt(parent.Map))
        {
            return;
        }

        var mote = (Mote)ThingMaker.MakeThing(moteDef);
        mote.exactPosition = position;
        mote.exactRotation = angle;
        GenSpawn.Spawn(mote, cell, parent.Map);
    }

    private void TickTurret()
    {
        if (forcedTarget.IsValid && !ForcedTargetStillExists())
        {
            ResetForcedTarget();
        }

        if (!CanFire)
        {
            return;
        }

        if (currentTarget.IsValid)
        {
            curRotation = (currentTarget.Cell.ToVector3Shifted() - parent.DrawPos).AngleFlat() + Props.angleOffset;
        }

        AttackVerb.VerbTick();
        if (AttackVerb.state == VerbState.Bursting)
        {
            return;
        }

        if (burstWarmupTicksLeft > 0)
        {
            burstWarmupTicksLeft--;
            if (burstWarmupTicksLeft == 0 && !AttackVerb.TryStartCastOn(currentTarget, surpriseAttack: false, canHitNonTargetPawns: true, preventFriendlyFire: false, nonInterruptingSelfCast: true))
            {
                //Moved out of range or sight during the warm-up; look again on the next interval.
                currentTarget = LocalTargetInfo.Invalid;
            }
            return;
        }

        if (burstCooldownTicksLeft > 0)
        {
            burstCooldownTicksLeft--;
        }

        if (burstCooldownTicksLeft <= 0 && parent.IsHashIntervalTick(StartShootIntervalTicks))
        {
            TryStartShootSomething();
        }
    }

    private void TryStartShootSomething()
    {
        var target = LocalTargetInfo.Invalid;
        if (forcedTarget.IsValid && AttackVerb.CanHitTarget(forcedTarget))
        {
            target = forcedTarget;
        }
        //A set target that's out of range or sight for now stays set; meanwhile the turret picks its own, if allowed.
        else if (fireAtWill || !PlayerControlled)
        {
            target = CanKeepCurrentTarget()
                ? currentTarget
                : AttackTargetFinder.BestShootTargetFromCurrentPosition(this, TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable)?.Thing;
        }

        if (target.IsValid)
        {
            currentTarget = target;
            burstWarmupTicksLeft = Mathf.Max(1, TurretProps.warmupTime.SecondsToTicks());
        }
        else
        {
            currentTarget = LocalTargetInfo.Invalid;
            burstWarmupTicksLeft = 0;
        }
    }

    //An automatic target is kept until it dies, goes down, or leaves range or line of fire, rather than switching to
    //whatever the target search ranks highest at each burst.
    private bool CanKeepCurrentTarget()
    {
        if (!currentTarget.HasThing)
        {
            return false;
        }

        var thing = currentTarget.Thing;
        if (thing.Destroyed || !thing.Spawned || thing.Map != parent.Map || thing is Pawn { Dead: true } or Pawn { Downed: true })
        {
            return false;
        }

        return AttackVerb.CanHitTarget(currentTarget);
    }

    private bool ForcedTargetStillExists()
    {
        if (!forcedTarget.HasThing)
        {
            return true;
        }

        var thing = forcedTarget.Thing;
        return !thing.Destroyed && thing.Spawned && thing.Map == parent.Map;
    }

    private bool InRange(LocalTargetInfo target)
    {
        if (!target.IsValid || !parent.Spawned)
        {
            return false;
        }

        var verbProps = AttackVerb.verbProps;
        var distanceSquared = (target.Cell - parent.Position).LengthHorizontalSquared;
        return distanceSquared <= verbProps.range * verbProps.range && distanceSquared >= verbProps.minRange * verbProps.minRange;
    }

    public void SetForcedTarget(LocalTargetInfo target)
    {
        forcedTarget = target;
        //Drop a warm-up on another target so the new one is taken on the next interval.
        if (burstWarmupTicksLeft > 0 && currentTarget != target)
        {
            currentTarget = LocalTargetInfo.Invalid;
            burstWarmupTicksLeft = 0;
        }
    }

    public void ResetForcedTarget()
    {
        if (forcedTarget.IsValid && currentTarget == forcedTarget && AttackVerb.state != VerbState.Bursting)
        {
            currentTarget = LocalTargetInfo.Invalid;
            burstWarmupTicksLeft = 0;
        }
        forcedTarget = LocalTargetInfo.Invalid;
    }

    //Gizmos of several selected mechs group into one, and a grouped command runs for one of them only, so the
    //commands act on every selected shoulder turret.
    private static IEnumerable<CompShoulderTurret> SelectedTurrets()
    {
        foreach (var selected in Find.Selector.SelectedObjectsListForReading)
        {
            if (selected is ThingWithComps thing && thing.GetComp<CompShoulderTurret>() is { PlayerControlled: true } turret)
            {
                yield return turret;
            }
        }
    }

    private void BeginTargeting()
    {
        Find.Targeter.BeginTargeting(AttackVerb.verbProps.targetParams,
            action: target =>
            {
                foreach (var turret in SelectedTurrets().Where(turret => turret.InRange(target)))
                {
                    turret.SetForcedTarget(target);
                }
            },
            highlightAction: GenDraw.DrawTargetHighlight,
            targetValidator: target => SelectedTurrets().Any(turret => turret.InRange(target)),
            caster: parent as Pawn,
            mouseAttachment: SetTargetIcon);
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        //No base call: the base class adds a toggle for its own private fire-at-will flag, which this comp doesn't use.
        if (!PlayerControlled)
        {
            yield break;
        }

        yield return new Command_Toggle
        {
            defaultLabel = "KCC_ShoulderTurret_FireAtWill".Translate(),
            defaultDesc = "KCC_ShoulderTurret_FireAtWillDesc".Translate(),
            icon = FireAtWillIcon,
            isActive = () => fireAtWill,
            toggleAction = () => fireAtWill = !fireAtWill
        };

        yield return new Command_Action
        {
            defaultLabel = "KCC_ShoulderTurret_SetTarget".Translate(),
            defaultDesc = "KCC_ShoulderTurret_SetTargetDesc".Translate(),
            icon = SetTargetIcon,
            action = BeginTargeting
        };

        if (forcedTarget.IsValid)
        {
            yield return new Command_Action
            {
                defaultLabel = "KCC_ShoulderTurret_ClearTarget".Translate(),
                defaultDesc = "KCC_ShoulderTurret_ClearTargetDesc".Translate(),
                icon = ClearTargetIcon,
                action = () =>
                {
                    foreach (var turret in SelectedTurrets())
                    {
                        turret.ResetForcedTarget();
                    }
                }
            };
        }
    }

    public override void PostDrawExtraSelectionOverlays()
    {
        base.PostDrawExtraSelectionOverlays();
        if (!parent.Spawned)
        {
            return;
        }

        var verbProps = AttackVerb.verbProps;
        if (verbProps.range > 0f && verbProps.range < GenRadial.MaxRadialPatternRadius)
        {
            GenDraw.DrawRadiusRing(parent.Position, verbProps.range);
        }
        if (verbProps.minRange > 0f && verbProps.minRange < GenRadial.MaxRadialPatternRadius)
        {
            GenDraw.DrawRadiusRing(parent.Position, verbProps.minRange);
        }

        if (forcedTarget.IsValid)
        {
            GenDraw.DrawLineBetween(parent.DrawPos, forcedTarget.CenterVector3);
            GenDraw.DrawTargetHighlight(forcedTarget);
        }
    }

    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        base.PostDeSpawn(map, mode);
        ResetForcedTarget();
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_TargetInfo.Look(ref forcedTarget, "kentrhForcedTarget");
        Scribe_Values.Look(ref fireAtWill, "kentrhFireAtWill", true);
    }
}
