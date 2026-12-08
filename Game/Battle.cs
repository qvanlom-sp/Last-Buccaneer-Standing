namespace Blackwake.Game;

public enum BattleResult { InProgress, Victory, Defeat }
public enum BattleEndReason { None, TreasureClaimed, RaidEnded, EnemySunk, PortCaptured, PlayerSunk, CannonsDestroyed, NoMannedCannons, TimeExpired, Retreated }
public enum GateKind { Multiply, Enlarge, Fire, Barrier }

public sealed class Shot(int id, float x, float y, float speed, float drift, float damage, bool burning, CannonKind kind, float scale = 1)
{
    public int Id { get; } = id;
    public float X { get; set; } = x;
    public float Y { get; set; } = y;
    public float Speed { get; } = speed;
    public float Drift { get; } = drift;
    public float Damage { get; set; } = damage;
    public bool Burning { get; set; } = burning;
    public CannonKind Kind { get; } = kind;
    public float Scale { get; set; } = scale;
    public float Radius => (Kind == CannonKind.Heavy ? 7 : Kind is CannonKind.Scatter or CannonKind.Rapid ? 3 : 5) * Scale;
    public bool FromPlayer => Speed > 0;

    internal bool Crosses(float start, float target) => FromPlayer ? start < target && X >= target : start > target && X <= target;
    internal float HeightAt(float oldX, float oldY, float target) =>
        oldY + (Y - oldY) * ((target - oldX) / (X - oldX));
}

public sealed record Gate(float X, float Center, float Amplitude, float Phase, float Frequency,
    GateKind Kind, float Radius, float Width, float Factor)
{
    public float Health { get; set; } = 70;
    public bool Destroyed => Kind == GateKind.Barrier && Health <= 0;
    public float Y(float time) => Center + Amplitude * MathF.Sin(time * Frequency + Phase);
}

public sealed class Battle
{
    public const int ArenaWidth = 900;
    public const int ArenaHeight = 440;
    public const int ArenaCenterY = ArenaHeight / 2;
    internal const int FirstSkiffY = 85;
    internal const int SecondSkiffY = ArenaHeight - FirstSkiffY;

    private static readonly PirateCard SkeletonGunner = new(0, "Skeleton gunner", "", 30, 40, 0);
    private static readonly ShipSpec Skiff = new(ShipKind.Sloop, "Skeleton skiff", "Skiff", 1, 1, 1, 44, 86, 0, 0, 1);
    private const float FortWarning = .75f;
    private readonly List<Shot> shots = [];
    private readonly List<CombatVessel> reinforcements = [];
    private readonly List<BattleEffect> effects = [];
    private readonly Random random;
    private readonly HazardKind[] hazards = Enum.GetValues<HazardKind>();
    private readonly float[] stages;
    private float nextGateNotice;
    private int nextShotId;
    private int nextStage;
    private int nextEffectId;
    private float poisonRemaining;
    private float poisonDamage;

    public Battle(Campaign campaign, Random? random = null)
    {
        this.random = random ?? Random.Shared;
        Encounter = campaign.BattleTarget.Encounter;
        var playerShip = campaign.Ship with { Name = campaign.ShipName(campaign.Ship.Kind) };
        Player = new(playerShip, campaign.Hull, campaign.Speed, true,
            campaign.Loadout.Mounts, campaign.GetPirate);
        var region = campaign.BattleTarget.Region;
        var blackbeard = Encounter.Kind == EncounterKind.Overlord && Campaign.RequiresGalleon(region);
        var enemy = blackbeard ? EnemyFleet.Blackbeard : EnemyFleet.For(Encounter);
        var ship = Shipyard.GetShip(enemy.Ship);
        var hullBoost = IsMerchant ? 1.40f : IsFort ? Encounter.Difficulty switch
        {
            0 => 1.74f,
            1 => 2.30f,
            _ => 2.68f
        } : 1.60f + .14f * Encounter.Difficulty;
        if ((Encounter.Kind is EncounterKind.Overlord or EncounterKind.Fort) &&
            SeaChart.Regions[region].Skulls == 5) hullBoost *= 1.12f;
        var revolt = Encounter.RevoltLevel;
        HazardLevel = Math.Min(3, Encounter.Difficulty + (SeaChart.Regions[region].Skulls == 5 ? 1 : 0) + (revolt > 0 ? 1 : 0));
        Enemy = new(ship, (int)MathF.Round(ship.Hull * enemy.HullScale * hullBoost * (1 + .15f * revolt)), ship.Speed, false,
            enemy.Mounts, revolt == 0 ? enemy.GetGunner : id => StrengthenGunner(enemy.GetGunner(id), revolt), isFort: IsFort);
        stages = blackbeard ? [.76f, .50f, .25f] : Encounter.Kind == EncounterKind.Overlord || !IsMerchant && Encounter.Difficulty == 2
            ? [.68f, .34f] : !IsMerchant && Encounter.Difficulty == 1 ? [.50f] : [];
        this.random.Shuffle(hazards);
        Gates = CreateGates();
        if (campaign.Save.MysteryAmbush is { Name: MysterySite.Wreckers })
        {
            Hazard = new(HazardKind.Lightning, Time);
            Announce(Hazard.Name, true);
        }
        if (IsFort)
        {
            for (var index = 0; index < Enemy.Guns.Count; index++)
            {
                Enemy.Guns[index].Cooldown = 1.05f + index * .8f;
                Enemy.Guns[index].Salvos = index;
            }
        }
    }

    public Encounter Encounter { get; }
    public CombatVessel Player { get; }
    public CombatVessel Enemy { get; }
    public bool IsMerchant => Encounter.Kind == EncounterKind.Merchant;
    public bool IsFort => Encounter.Kind == EncounterKind.Fort;
    public float Time { get; private set; }
    public float CombatTime { get; private set; }
    public int HazardLevel { get; }
    public float Duration => IsMerchant ? 30 : Encounter.Kind == EncounterKind.Overlord
        ? 100 + 10 * Encounter.Difficulty
        : 85 + 8 * Encounter.Difficulty;
    public float TargetY { get; set; } = ArenaCenterY;
    public int Loot { get; private set; }
    public int Prize => Loot + (Result == BattleResult.Victory ? Encounter.Reward : 0);
    public int DoubloonsLost { get; internal set; }
    public PirateCard? MercyOffer { get; internal set; }
    internal bool Settled { get; set; }
    public bool Retreated => EndReason == BattleEndReason.Retreated;
    public BattleResult Result { get; private set; }
    public BattleEndReason EndReason { get; private set; }
    public string Notice { get; private set; } = "Cannons firing";
    public IReadOnlyList<Shot> Shots => shots;
    public IReadOnlyList<CombatVessel> Reinforcements => reinforcements;
    public IReadOnlyList<BattleEffect> Effects => effects;
    public IReadOnlyList<Gate> Gates { get; }
    public BattleHazard? Hazard { get; private set; }
    public bool Poisoned => poisonRemaining > 0;
    private float StageFloor => nextStage < stages.Length ? Enemy.MaxHull * stages[nextStage] : 0;

    public void Withdraw()
    {
        if (Result != BattleResult.InProgress) return;
        End(BattleResult.Defeat, BattleEndReason.Retreated);
    }

    public void Step(float delta, int direction)
    {
        if (Result != BattleResult.InProgress) return;
        Time += delta;
        if (effects.Count > 0) effects.RemoveAll(effect => effect.ExpiresAt <= Time);
        var distance = Player.Speed * delta;
        if (direction != 0) TargetY = Math.Clamp(Player.Y + direction * distance, Player.MinY, Player.MaxY);
        Player.Steer(TargetY, distance);
        if (poisonRemaining > 0)
        {
            var poisonTick = Math.Min(delta, poisonRemaining);
            poisonRemaining -= poisonTick;
            Player.HitHull(poisonDamage * poisonTick, false);
        }
        if (Hazard is { } hazard)
        {
            if (hazard.Step(this, delta))
            {
                Hazard = null;
                Announce(hazard.Kind == HazardKind.Skeletons ? "Skeleton skiffs joined the fight" : "Open fire", true);
            }
            if (Player.Hull <= 0) End(BattleResult.Defeat, BattleEndReason.PlayerSunk);
            return;
        }

        CombatTime += delta;
        if (!IsFort)
        {
            var target = IsMerchant ? ArenaCenterY + 56 * MathF.Sin(Time * .53f) :
                ArenaCenterY + .34f * (Player.Y - ArenaCenterY) + 71 * MathF.Sin(Time * .78f);
            Enemy.Steer(target, Enemy.Speed * (IsMerchant ? .34f : .48f) * delta);
        }

        Fire(Player, delta);
        Fire(Enemy, delta);
        for (var index = 0; index < reinforcements.Count; index++)
        {
            var vessel = reinforcements[index];
            if (vessel.Hull <= 0) continue;
            vessel.Steer(85 + index * 250 + 38 * MathF.Sin(Time * 1.4f + index), vessel.Speed * delta);
            Fire(vessel, delta);
            vessel.Burn(delta);
            if (vessel.Hull <= 0) SinkSkiff(vessel);
        }
        AdvanceShots(delta);
        Player.Burn(delta);
        Enemy.Burn(delta, StageFloor);

        if (Player.Hull <= 0) End(BattleResult.Defeat, BattleEndReason.PlayerSunk);
        else if (IsMerchant && Enemy.Chests.All(chest => chest.Health <= 0))
            End(BattleResult.Victory, BattleEndReason.TreasureClaimed);
        else if (Enemy.Hull <= 0)
            End(BattleResult.Victory, IsFort ? BattleEndReason.PortCaptured : BattleEndReason.EnemySunk);
        else if (nextStage < stages.Length && Enemy.Hull <= StageFloor)
            BeginStage();
        else if (Player.Guns.All(gun => !gun.CanFire) && !shots.Any(shot => shot.FromPlayer) && !Enemy.IsBurning)
            End(BattleResult.Defeat, Player.Guns.Count > 0 && Player.Guns.All(gun => gun.Health <= 0)
                ? BattleEndReason.CannonsDestroyed : BattleEndReason.NoMannedCannons);
        else if (CombatTime >= Duration)
            End(IsMerchant ? BattleResult.Victory : BattleResult.Defeat,
                IsMerchant ? BattleEndReason.RaidEnded : BattleEndReason.TimeExpired);
    }

    private void Fire(CombatVessel vessel, float delta)
    {
        var shoreBattery = IsFort && vessel == Enemy;
        foreach (var gun in vessel.Guns)
        {
            if (!gun.CanFire) continue;
            gun.Cooldown -= delta;
            if (shoreBattery && gun.Cooldown <= FortWarning && gun.LockedDrift is null)
                LockFortAim(gun);
            if (gun.Cooldown > 0) continue;
            Launch(vessel, gun);
            gun.LockedDrift = null;
            gun.Cooldown += ReloadTime(gun) * (shoreBattery ? Encounter.Difficulty == 0 ? 1.68f : 1.29f :
                vessel.IsSupport ? 2.1f : 1);
        }
    }

    private void LockFortAim(Gun gun)
    {
        var speed = Campaign.Cannons[(int)gun.Kind].Speed;
        // Vary the threat around the locked position, giving a moving ship time to dodge.
        var offset = ((gun.Salvos++ + 1) % 3 - 1) * (24 + 5 * Encounter.Difficulty);
        var target = Math.Clamp(Player.Y + offset, Player.MinY, Player.MaxY);
        var travelTime = (gun.X - Player.RailX) / speed;
        gun.LockedDrift = (target - Enemy.Y - gun.Lane) / travelTime + Spread(gun, speed) * .4f;
    }

    public float FortAimAtPlayerRail(Gun gun) => Enemy.Y + gun.Lane +
        (gun.LockedDrift ?? 0) * (gun.X - Player.RailX) / Campaign.Cannons[(int)gun.Kind].Speed;

    private float Spread(Gun gun, float speed) => gun.Gunner is { AimSpread: > 0 } gunner
        ? (random.NextSingle() * 2 - 1) * gunner.AimSpread * speed
        : 0;

    private static float ReloadTime(Gun gun) =>
        Campaign.Cannons[(int)gun.Kind].Reload * gun.Gunner!.ReloadScale;

    private static PirateCard StrengthenGunner(PirateCard gunner, int revolt) => gunner with
    {
        Swiftness = Math.Min(100, gunner.Swiftness + 4 * revolt),
        Accuracy = Math.Min(100, gunner.Accuracy + 4 * revolt)
    };

    private void Launch(CombatVessel vessel, Gun gun)
    {
        var spec = Campaign.Cannons[(int)gun.Kind];
        var y = vessel.Y + gun.Lane;
        var direction = vessel.IsPlayer ? 1 : -1;
        if (random.NextSingle() < gun.Gunner!.MisfireChance)
        {
            AddEffect(EffectKind.Misfire, gun.X + direction * 10, y, .75f, direction);
            return;
        }
        var speed = vessel.IsPlayer ? spec.Speed : -spec.Speed;
        var aim = gun.LockedDrift ?? Spread(gun, spec.Speed);
        var damage = spec.Damage;
        if (vessel == Enemy)
        {
            damage *= 1 + .06f * Encounter.RevoltLevel;
            if (IsFort) damage *= Encounter.Difficulty == 0 ? .94f : 1 + .17f * Encounter.Difficulty;
        }
        var flashScale = gun.Kind == CannonKind.Heavy ? 1.25f : gun.Kind is CannonKind.Scatter or CannonKind.Rapid ? .8f : 1;
        AddEffect(EffectKind.Muzzle, gun.X + direction * 14, y, flashScale, direction);
        AddShot(gun.X, y, speed, aim, damage, gun.Kind == CannonKind.Fire, gun.Kind);
        if (gun.Kind != CannonKind.Scatter) return;
        AddShot(gun.X, y, speed, aim - 27, damage, false, gun.Kind);
        AddShot(gun.X, y, speed, aim + 27, damage, false, gun.Kind);
    }

    private Gate[] CreateGates()
    {
        List<GateKind> kinds = [];
        foreach (var kind in Enum.GetValues<GateKind>())
        {
            var count = random.Next(100) switch
            {
                < 30 => 0,
                < 70 => 1,
                < 90 => 2,
                _ => 3
            };
            for (var copy = 0; copy < count; copy++) kinds.Add(kind);
        }
        if (kinds.Count == 0) return [];

        var order = kinds.ToArray();
        random.Shuffle(order);
        var gates = new Gate[order.Length];
        const float left = 210;
        const float right = 690;
        var slotWidth = (right - left) / gates.Length;
        for (var index = 0; index < gates.Length; index++)
        {
            var kind = order[index];
            var factor = kind switch
            {
                GateKind.Multiply => random.Next(2, 6),
                GateKind.Enlarge => random.Next(5, 9) * .25f,
                _ => 1f
            };
            // Keep gates in crossing order and leave a gap even for the densest roll.
            var width = Roll(24, Math.Min(58, slotWidth - 8));
            var x = left + index * slotWidth + Roll(width / 2 + 4, slotWidth - width / 2 - 4);
            var radius = Roll(17, 44);
            var amplitude = Roll(18, 78);
            var margin = radius + amplitude + 8;
            gates[index] = new(x, Roll(margin, ArenaHeight - margin), amplitude, Roll(0, MathF.Tau),
                Roll(.42f, 1.32f), kind, radius, width, factor);
        }
        return gates;

        float Roll(float min, float max) => min + random.NextSingle() * (max - min);
    }

    private void BeginStage()
    {
        Hazard = new(hazards[nextStage++], Time);
        shots.Clear();
        foreach (var gun in Enemy.Guns) gun.LockedDrift = null;
        Announce(Hazard.Name, true);
    }

    internal void HazardStrike(EffectKind kind, float y, float radius, float damage, bool poison = false)
    {
        AddEffect(kind, Player.RailX, y, radius / 24);
        if (Math.Abs(Player.Y - y) > radius + Player.Radius * .3f) return;
        Player.HitHull(damage, false);
        if (poison)
        {
            poisonRemaining = 4 + .6f * HazardLevel;
            poisonDamage = 2.25f * (1 + .32f * HazardLevel);
        }
    }

    internal void SpawnSkeletons()
    {
        for (var index = 0; index < 2; index++)
        {
            var gunner = StrengthenGunner(SkeletonGunner, HazardLevel * 3);
            var vessel = new CombatVessel(Skiff, Skiff.Hull + 14 * HazardLevel, Skiff.Speed + 8 * HazardLevel, false,
                [new(new(0, 0, 0), HazardLevel >= 2 ? CannonKind.Rapid : CannonKind.Roundshot, GunnerId: 0)],
                _ => gunner, 650 + 55 * index);
            vessel.Steer(index == 0 ? FirstSkiffY : SecondSkiffY, ArenaHeight);
            vessel.Guns[0].Cooldown = 1 + index * .45f;
            reinforcements.Add(vessel);
            AddEffect(EffectKind.Skeletons, vessel.CenterX, vessel.Y, 1);
        }
    }

    private void End(BattleResult result, BattleEndReason reason)
    {
        Result = result;
        EndReason = reason;
        Hazard = null;
        if (Player.Hull <= 0) ExplodeVessel(Player);
        if (Enemy.Hull <= 0) ExplodeVessel(Enemy);
        shots.Clear();
    }

    private void AdvanceShots(float delta)
    {
        // New projectiles join on the next step, beyond the gate that created them.
        for (var index = shots.Count - 1; index >= 0; index--)
        {
            var shot = shots[index];
            var oldX = shot.X;
            var oldY = shot.Y;
            shot.X += shot.Speed * delta;
            shot.Y += shot.Drift * delta;
            var target = shot.FromPlayer ? Enemy : Player;
            if (ApplyGates(shot, oldX, oldY, delta) || HitReinforcements(shot, oldX, oldY) || HitVessel(target, shot, oldX, oldY))
            {
                shots.RemoveAt(index);
                continue;
            }

            var passedTarget = shot.Crosses(oldX, target.HullImpactX);
            if (!passedTarget && shot.Y is >= 0 and <= ArenaHeight) continue;
            var x = passedTarget ? target.HullImpactX : shot.X;
            var y = passedTarget ? shot.HeightAt(oldX, oldY, x) : shot.Y;
            if (y is < 0 or > ArenaHeight)
            {
                y = Math.Clamp(y, 0, ArenaHeight);
                x = oldX + (shot.X - oldX) * ((y - oldY) / (shot.Y - oldY));
            }
            if (IsFort && shot.FromPlayer) x = Math.Min(x, target.RailX - 38);
            AddEffect(EffectKind.Splash, Math.Clamp(x, 8, 892), Math.Clamp(y, 10, 410),
                Math.Clamp(shot.Radius / 5f, .65f, 1.55f));
            shots.RemoveAt(index);
        }
    }

    private bool HitReinforcements(Shot shot, float oldX, float oldY)
    {
        if (!shot.FromPlayer) return false;
        foreach (var vessel in reinforcements)
        {
            if (vessel.Hull > 0 && HitVessel(vessel, shot, oldX, oldY)) return true;
        }
        return false;
    }

    private bool ApplyGates(Shot shot, float oldX, float oldY, float delta)
    {
        if (Gates.Count == 0 || Math.Max(oldX, shot.X) < Gates[0].X || Math.Min(oldX, shot.X) > Gates[^1].X) return false;
        for (var index = 0; index < Gates.Count; index++)
        {
            var gate = Gates[shot.FromPlayer ? index : Gates.Count - 1 - index];
            if (gate.Destroyed || !shot.Crosses(oldX, gate.X)) continue;
            var crossing = (gate.X - oldX) / (shot.X - oldX);
            var gateY = gate.Y(CombatTime - delta * (1 - crossing));
            if (Math.Abs(shot.HeightAt(oldX, oldY, gate.X) - gateY) > gate.Radius + shot.Radius) continue;
            switch (gate.Kind)
            {
                case GateKind.Multiply:
                    for (var copy = 1; copy < (int)gate.Factor; copy++)
                    {
                        var drift = shot.Drift + ((copy + 1) / 2) * (copy % 2 == 1 ? 13 : -13);
                        AddShot(shot.X, shot.Y, shot.Speed, drift, shot.Damage, shot.Burning, shot.Kind, shot.Scale);
                    }
                    Announce(shot.FromPlayer ? $"Cannonballs ×{gate.Factor:0}" : $"Enemy cannonballs ×{gate.Factor:0}");
                    break;
                case GateKind.Enlarge:
                    shot.Scale *= gate.Factor;
                    shot.Damage *= gate.Factor;
                    Announce(shot.FromPlayer ? "Cannonball enlarged" : "Enemy cannonball enlarged");
                    break;
                case GateKind.Fire:
                    shot.Burning = true;
                    Announce(shot.FromPlayer ? "Cannonball ignited" : "Enemy cannonball ignited");
                    break;
                case GateKind.Barrier:
                    gate.Health -= shot.Damage;
                    if (gate.Destroyed)
                    {
                        AddEffect(EffectKind.Barricade, gate.X, gateY, 1.5f);
                        Announce("Floating barrier destroyed", true);
                    }
                    else Announce(shot.FromPlayer ? "Your shot hit the floating barrier" : "Floating barrier stopped enemy fire");
                    return true;
            }
        }
        return false;
    }

    private bool HitVessel(CombatVessel target, Shot shot, float oldX, float oldY)
    {
        if (shot.FromPlayer ? shot.X < target.RailX : shot.X > target.RailX) return false;
        if (target.FindImpact(shot, oldX, oldY) is { } part)
        {
            part.Health = Math.Max(0, part.Health - shot.Damage);
            switch (part)
            {
                case Gun when part.Health <= 0:
                    AddEffect(EffectKind.Cannon, part.X, target.Y + part.Lane, .85f);
                    Announce(target.IsPlayer ? "Your cannon was disabled" : "Enemy cannon disabled", true);
                    break;
                case Barricade:
                    if (part.Health <= 0) AddEffect(EffectKind.Barricade, part.X, target.Y + part.Lane, .8f);
                    Announce(part.Health <= 0
                        ? (target.IsPlayer ? "Your barricade was destroyed" : "Enemy barricade destroyed")
                        : (target.IsPlayer ? "Your barricade blocked enemy fire" : "Enemy barricade blocked your shot"), true);
                    break;
                case Treasure cargo when cargo.Health <= 0:
                    Loot += cargo.Gold;
                    Announce($"+{cargo.Gold} Doubloons recovered", true);
                    break;
            }
            return true;
        }

        if (!shot.Crosses(oldX, target.HullImpactX) ||
            Math.Abs(shot.HeightAt(oldX, oldY, target.HullImpactX) - target.Y) > target.Radius + shot.Radius) return false;
        target.HitHull(shot.Damage, shot.Burning, target == Enemy ? StageFloor : 0);
        if (target.IsSupport && target.Hull <= 0) SinkSkiff(target);
        return true;
    }

    private void SinkSkiff(CombatVessel vessel)
    {
        ExplodeVessel(vessel);
        Announce("Skeleton skiff sunk", true);
    }

    private void ExplodeVessel(CombatVessel vessel) =>
        AddEffect(EffectKind.Ship, vessel.CenterX, vessel.Y, Math.Clamp(vessel.Radius / 34f, .8f, 2.8f));

    private void AddEffect(EffectKind kind, float x, float y, float scale, int direction = 1)
    {
        var duration = kind switch
        {
            EffectKind.Muzzle or EffectKind.Misfire => .8f,
            EffectKind.Splash => .75f,
            EffectKind.Ship => 2.25f,
            _ => 1.1f
        };
        effects.Add(new(++nextEffectId, kind, x, y, scale, Time + duration, direction));
    }

    private void AddShot(float x, float y, float speed, float drift, float damage, bool burning, CannonKind kind, float scale = 1) =>
        shots.Add(new(++nextShotId, x, y, speed, drift, damage, burning, kind, scale));

    private void Announce(string notice, bool urgent = false)
    {
        if (Time < nextGateNotice && !urgent) return;
        Notice = notice;
        nextGateNotice = Time + .75f;
    }
}
