using System;
using System.Collections.Generic;
using ProjectHB.RoundProgression;
using UnityEngine;
using UnityEngine.InputSystem;
using MatchProgression = ProjectHB.RoundProgression.RoundProgression;

namespace ProjectHB.PvP
{
    public readonly struct ArenaHero
    {
        public ArenaHero(string name, string role, int health, float speed, Color32 accent, float skillPower)
        {
            Name = name;
            Role = role;
            Health = health;
            Speed = speed;
            Accent = accent;
            SkillPower = skillPower;
        }

        public string Name { get; }
        public string Role { get; }
        public int Health { get; }
        public float Speed { get; }
        public Color32 Accent { get; }
        public float SkillPower { get; }
    }

    [RequireComponent(typeof(Camera))]
    public sealed class TeamDeathmatchArena : MonoBehaviour
    {
        public const int PlayerId = 1;
        public const int TeamSize = 5;
        public const int ParticipantCount = TeamSize * 2;

        [SerializeField] private Material arenaMaterial;

        private const float AttackRange = 1.65f;
        private const float AttackSearchRange = 3.2f;
        private readonly Fighter[] fighters = new Fighter[ParticipantCount];
        private readonly ArenaLayout layout = new ArenaLayout();
        private readonly float[] cooldownEnds = new float[4];
        private readonly float[] baseCooldowns = { 3f, 7f, 5f, 12f };
        private readonly int[] stats = new int[Enum.GetValues(typeof(TraitStat)).Length];
        private readonly HashSet<int> firstHits = new HashSet<int>();
        private readonly Plane ground = new Plane(Vector3.up, Vector3.zero);
        private readonly Color blue = new Color32(74, 182, 244, 255);
        private readonly Color red = new Color32(252, 115, 101, 255);
        private Camera view;
        private Transform world;
        private Transform marker;
        private Transform effect;
        private LineRenderer rangeOutline;
        private LineRenderer aimOutline;
        private MaterialPropertyBlock colors;
        private MatchProgression progression;
        private int[] variants;
        private ArenaHero playerHero;
        private SkillSlot? pendingSkill;
        private bool pendingAttack;
        private bool attackOrder;
        private bool seekAlongPath;
        private Fighter attackTarget;
        private Vector3 attackDestination;
        private float hideMarkerAt;
        private float hideEffectAt;

        public event Action<int, int> Eliminated;
        public Func<Vector2, bool> PointerOverHud { private get; set; }
        public bool IsFighting { get; private set; }
        public SkillSlot? PendingSkill => pendingSkill;
        public Vector3 PlayerPosition => fighters[0].Root.position;
        public int PlayerHealth => Mathf.CeilToInt(fighters[0].Health);
        public int PlayerMaxHealth => Mathf.RoundToInt(fighters[0].MaxHealth);
        public bool PlayerAlive => fighters[0].Alive;

        private void Awake()
        {
            view = GetComponent<Camera>();
            colors = new MaterialPropertyBlock();
            world = new GameObject("Arena Geometry").transform;
            world.SetParent(transform, true);
            BuildFloor();
            for (int i = 0; i < fighters.Length; i++)
                fighters[i] = CreateFighter(i + 1, TeamAt(i), ArenaLayout.Spawn(TeamAt(i), i % TeamSize));
            marker = Shape(PrimitiveType.Cylinder, "Move Target", world, Vector3.zero, new Vector3(.36f, .025f, .36f), blue);
            effect = Shape(PrimitiveType.Cylinder, "Skill Area", world, Vector3.zero, Vector3.one, blue);
            rangeOutline = CreateOutline("Cast Range");
            aimOutline = CreateOutline("Target Point");
            EndCombat();
        }

        private void OnDestroy()
        {
            if (world != null)
                Destroy(world.gameObject);
        }

        public static Team TeamAt(int slot) => slot < TeamSize ? Team.Blue : Team.Red;

        public void PrepareRound(MatchProgression choices, int[] equippedVariants, ArenaHero[] lineup)
        {
            EndCombat();
            progression = choices;
            variants = equippedVariants;
            playerHero = lineup[0];
            Array.Clear(cooldownEnds, 0, cooldownEnds.Length);
            for (int i = 0; i < fighters.Length; i++)
                SetHero(fighters[i], lineup[i], i == 0 ? 1f : .88f, i == 0 ? 1f : .85f);
            ApplyPlayerStats();
        }

        public void BeginCombat()
        {
            ApplyPlayerStats();
            IsFighting = true;
        }

        private void ApplyPlayerStats()
        {
            Array.Clear(stats, 0, stats.Length);
            firstHits.Clear();
            TraitDefinition linePassive = progression.Line.IntrinsicPassive;
            stats[(int)linePassive.Stat] = linePassive.BaseValue;
            foreach (TraitPassiveOption passive in progression.Passives)
                stats[(int)passive.Trait.Stat] += passive.Trait.BaseValue;
            foreach (TraitOffer selected in progression.SelectedTraits)
                stats[(int)selected.Trait.Stat] += selected.Value;

            Fighter player = fighters[0];
            float maxHealth = Mathf.Round(playerHero.Health * (1f + Bonus(TraitStat.MaxHealth)));
            if (player.Alive)
                player.Health = Mathf.Clamp(player.Health + maxHealth - player.MaxHealth, 0f, maxHealth);
            player.MaxHealth = maxHealth;
            player.Speed = playerHero.Speed * (1f + Bonus(TraitStat.MoveSpeed));
            UpdateHealthBar(player);
        }

        public void EndCombat()
        {
            IsFighting = false;
            StopPlayer();
            marker.gameObject.SetActive(false);
            effect.gameObject.SetActive(false);
        }

        public float GetCooldown(SkillSlot slot) => Mathf.Max(0f, cooldownEnds[(int)slot] - Time.time);

        public bool TryGetMarker(int slot, out Vector2 position)
        {
            Fighter fighter = fighters[slot];
            Vector3 groundPosition = fighter.Root.position;
            position = new Vector2(groundPosition.x / (ArenaLayout.HalfWidth * 2f) + .5f,
                .5f - groundPosition.z / (ArenaLayout.HalfDepth * 2f));
            return fighter.Alive;
        }

        public void MovePlayer(Vector3 point)
        {
            if (!IsFighting || !fighters[0].Alive)
                return;

            StopPlayer();
            SetMoveDestination(point);
        }

        public void StopPlayer()
        {
            attackOrder = false;
            seekAlongPath = false;
            attackTarget = null;
            pendingSkill = null;
            pendingAttack = false;
            fighters[0].Path.Clear();
            fighters[0].Waypoint = 0;
            rangeOutline.enabled = false;
            aimOutline.enabled = false;
        }

        private void SetMoveDestination(Vector3 point)
        {
            Vector3 destination = layout.Constrain(point);
            PlanPath(fighters[0], destination);
            marker.position = destination + Vector3.up * .04f;
            marker.gameObject.SetActive(true);
            hideMarkerAt = Time.time + .45f;
        }

        public void OrderAttackMove(Vector3 point)
        {
            Fighter player = fighters[0];
            if (!IsFighting || !player.Alive)
                return;

            StopPlayer();
            attackDestination = layout.Constrain(point);
            attackTarget = FindEnemy(player, point, 1.05f);
            seekAlongPath = attackTarget == null;
            attackOrder = true;
            player.RepathAt = 0f;
            SetMoveDestination(attackDestination);
        }

        public bool TryUseSkill(SkillSlot slot, Vector3 aim)
        {
            Fighter player = fighters[0];
            if (!IsFighting || !player.Alive)
                return false;

            int level = progression.GetSkillLevel(slot);
            if (level == 0 || GetCooldown(slot) > 0f)
                return false;
            float range = TargetRange(slot);
            if (range > 0f && !IsWithinTargetRange(player.Root.position, aim, range))
                return false;

            int index = (int)slot;
            bool alternate = variants[index] == 1;
            float upgrades = level - 1;
            float power = playerHero.SkillPower * (1f + .72f * upgrades / (upgrades + 5f));
            cooldownEnds[index] = Time.time + baseCooldowns[index] *
                (1f - Mathf.Min(.55f, Bonus(TraitStat.CooldownReduction)));

            switch (slot)
            {
                case SkillSlot.Q:
                    if (alternate)
                        HitArea(player, WithinReach(player, aim, 5.5f), 1.55f, 34f * power);
                    else
                    {
                        Dash(player, aim, 2.7f);
                        HitArea(player, player.Root.position, 1.85f, 32f * power);
                    }
                    break;
                case SkillSlot.W:
                    if (alternate)
                    {
                        player.Health = Mathf.Min(player.MaxHealth, player.Health + 32f * power * (1f + Bonus(TraitStat.HealingReceived)));
                        UpdateHealthBar(player);
                    }
                    else
                        Shield(player, 36f * power);
                    ShowArea(player.Root.position, 1.25f, blue);
                    break;
                case SkillSlot.E:
                    if (alternate)
                        HitArea(player, WithinReach(player, aim, 5.2f), 1.7f, 18f * power, true);
                    else
                    {
                        Dash(player, aim, 4f);
                        ShowArea(player.Root.position, .8f, blue);
                    }
                    break;
                case SkillSlot.R:
                    if (alternate)
                    {
                        Shield(player, 50f * power);
                        for (int i = 1; i < TeamSize; i++)
                            if (fighters[i].Alive && Vector3.Distance(player.Root.position, fighters[i].Root.position) <= 4.5f)
                                Shield(fighters[i], 44f * power);
                        ShowArea(player.Root.position, 4.5f, blue);
                    }
                    else
                        HitArea(player, WithinReach(player, aim, 5.8f), 3.2f, 62f * power);
                    break;
            }
            return true;
        }

        private void Update()
        {
            if (!IsFighting)
                return;

            if (marker.gameObject.activeSelf && Time.time >= hideMarkerAt)
                marker.gameObject.SetActive(false);
            if (effect.gameObject.activeSelf && Time.time >= hideEffectAt)
                effect.gameObject.SetActive(false);

            ReadInput();
            for (int i = 0; i < fighters.Length && IsFighting; i++)
            {
                Fighter fighter = fighters[i];
                if (!fighter.Alive)
                    continue;
                if (i == 0)
                    UpdatePlayerOrder(fighter);
                else
                    UpdateBot(fighter);
            }
            if (IsFighting)
                SeparateFighters();
        }

        private void SeparateFighters()
        {
            const float spacing = .72f;
            for (int a = 0; a < fighters.Length; a++)
            {
                if (!fighters[a].Alive)
                    continue;
                for (int b = a + 1; b < fighters.Length; b++)
                {
                    if (!fighters[b].Alive)
                        continue;
                    Transform first = fighters[a].Root;
                    Transform second = fighters[b].Root;
                    Vector3 offset = first.position - second.position;
                    float distanceSquared = offset.sqrMagnitude;
                    if (distanceSquared >= spacing * spacing)
                        continue;

                    float distance = Mathf.Sqrt(distanceSquared);
                    Vector3 axis = distance > .001f ? offset / distance : Vector3.forward;
                    Vector3 adjustment = axis * Mathf.Min((spacing - distance) * .5f, Time.deltaTime * 2f);
                    Vector3 firstPosition = layout.Constrain(first.position + adjustment);
                    Vector3 secondPosition = layout.Constrain(second.position - adjustment);
                    if (layout.CanTravel(first.position, firstPosition))
                        first.position = firstPosition;
                    if (layout.CanTravel(second.position, secondPosition))
                        second.position = secondPosition;
                }
            }
        }

        private void ReadInput()
        {
            Fighter player = fighters[0];
            if (!player.Alive)
                return;
            var keyboard = Keyboard.current;
            bool ctrl = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            if (keyboard != null && !ctrl)
            {
                if (keyboard.sKey.wasPressedThisFrame)
                {
                    StopPlayer();
                    return;
                }
                if (keyboard.escapeKey.wasPressedThisFrame)
                    CancelAim();
                if (keyboard.aKey.wasPressedThisFrame)
                {
                    pendingSkill = null;
                    pendingAttack = true;
                }
                if (keyboard.qKey.wasPressedThisFrame)
                    ArmSkill(SkillSlot.Q);
                if (keyboard.wKey.wasPressedThisFrame)
                    ArmSkill(SkillSlot.W);
                if (keyboard.eKey.wasPressedThisFrame)
                    ArmSkill(SkillSlot.E);
                if (keyboard.rKey.wasPressedThisFrame)
                    ArmSkill(SkillSlot.R);
            }

            var mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector2 screenPosition = mouse.position.ReadValue();
            if (PointerOverHud?.Invoke(screenPosition) == true)
            {
                aimOutline.enabled = false;
                return;
            }

            Ray ray = view.ScreenPointToRay(screenPosition);
            if (!ground.Raycast(ray, out float distance))
                return;

            Vector3 aim = ray.GetPoint(distance);
            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (FindEnemy(player, aim, 1.05f) != null)
                    OrderAttackMove(aim);
                else
                    MovePlayer(aim);
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (pendingSkill.HasValue && TryUseSkill(pendingSkill.Value, aim))
                    CancelAim();
                else if (pendingAttack)
                    OrderAttackMove(aim);
            }
            DrawAim(aim);
        }

        private void ArmSkill(SkillSlot slot)
        {
            if (progression.GetSkillLevel(slot) == 0 || GetCooldown(slot) > 0f)
                return;
            CancelAim();
            if (TargetRange(slot) > 0f)
                pendingSkill = slot;
            else
                TryUseSkill(slot, fighters[0].Root.position);
        }

        private void CancelAim()
        {
            pendingSkill = null;
            pendingAttack = false;
            rangeOutline.enabled = false;
            aimOutline.enabled = false;
        }

        private float TargetRange(SkillSlot slot)
        {
            bool alternate = variants[(int)slot] == 1;
            return slot switch
            {
                SkillSlot.Q => alternate ? 5.5f : 2.7f,
                SkillSlot.E => alternate ? 5.2f : 4f,
                SkillSlot.R => alternate ? 0f : 5.8f,
                _ => 0f
            };
        }

        private bool IsWithinTargetRange(Vector3 player, Vector3 point, float range)
        {
            return (player - point).sqrMagnitude <= range * range + .001f &&
                (layout.Constrain(point) - point).sqrMagnitude < .012f &&
                layout.CanTravel(player, point, 0f);
        }

        private void DrawAim(Vector3 aim)
        {
            if (!pendingSkill.HasValue && !pendingAttack)
                return;
            Vector3 player = fighters[0].Root.position;
            float range = pendingSkill.HasValue ? TargetRange(pendingSkill.Value) : AttackRange;
            Vector3 target = layout.Constrain(aim);
            bool valid = pendingAttack || IsWithinTargetRange(player, aim, range);
            PositionOutline(rangeOutline, player, range, new Color32(159, 233, 228, 255));
            PositionOutline(aimOutline, target, pendingAttack ? .42f : .65f, valid ? blue : red);
        }

        private void UpdatePlayerOrder(Fighter player)
        {
            if (!attackOrder)
            {
                FollowPath(player);
                return;
            }
            if (seekAlongPath && attackTarget != null && !attackTarget.Alive)
            {
                attackTarget = null;
                PlanPath(player, attackDestination);
            }
            if (seekAlongPath && attackTarget == null)
            {
                attackTarget = FindEnemy(player, player.Root.position, AttackSearchRange);
                if (attackTarget != null)
                    player.RepathAt = 0f;
            }
            if (attackTarget == null || !attackTarget.Alive)
            {
                if (!seekAlongPath || player.Waypoint >= player.Path.Count)
                    StopPlayer();
                else
                    FollowPath(player);
                return;
            }
            if (TryAttack(player, attackTarget))
            {
                StopPlayer();
                return;
            }
            if (Vector3.Distance(player.Root.position, attackTarget.Root.position) <= AttackRange &&
                layout.CanTravel(player.Root.position, attackTarget.Root.position, 0f))
            {
                AnimateMotion(player, false);
                return;
            }
            if (Time.time >= player.RepathAt)
            {
                PlanPath(player, attackTarget.Root.position);
                player.RepathAt = Time.time + .17f;
            }
            FollowPath(player);
        }

        private void UpdateBot(Fighter fighter)
        {
            Fighter target = FindEnemy(fighter, fighter.Root.position, float.PositiveInfinity);
            if (target == null)
                return;

            float distance = Vector3.Distance(fighter.Root.position, target.Root.position);
            if (distance > AttackRange * .88f || !layout.CanTravel(fighter.Root.position, target.Root.position, 0f))
            {
                if (Time.time >= fighter.RepathAt)
                {
                    PlanPath(fighter, target.Root.position);
                    fighter.RepathAt = Time.time + .24f;
                }
                FollowPath(fighter);
            }
            else
                AnimateMotion(fighter, false);
            TryAttack(fighter, target);
        }

        private Fighter FindEnemy(Fighter fighter, Vector3 center, float range)
        {
            Fighter nearest = null;
            float best = range * range;
            foreach (Fighter candidate in fighters)
            {
                if (!candidate.Alive || candidate.Team == fighter.Team)
                    continue;
                float distance = (candidate.Root.position - center).sqrMagnitude;
                if (distance <= best)
                {
                    nearest = candidate;
                    best = distance;
                }
            }
            return nearest;
        }

        private bool TryAttack(Fighter attacker, Fighter victim)
        {
            if (Time.time < attacker.AttackAt || Vector3.Distance(attacker.Root.position, victim.Root.position) > AttackRange ||
                !layout.CanTravel(attacker.Root.position, victim.Root.position, 0f))
                return false;

            Face(attacker, victim.Root.position);
            bool isPlayer = attacker.Id == PlayerId;
            attacker.AttackAt = Time.time + (isPlayer ? .58f : .86f);
            float damage = isPlayer ? 20f : 17f;
            if (isPlayer && attacker.Health <= attacker.MaxHealth * .35f)
                damage *= 1.08f;
            DealDamage(attacker, victim, damage);
            return true;
        }

        private void HitArea(Fighter attacker, Vector3 center, float radius, float damage, bool slow = false)
        {
            ShowArea(center, radius, blue);
            foreach (Fighter victim in fighters)
            {
                if (!IsFighting)
                    break;
                if (!victim.Alive || victim.Team == attacker.Team || (victim.Root.position - center).sqrMagnitude > radius * radius ||
                    !layout.CanTravel(center, victim.Root.position, 0f))
                    continue;

                if (slow)
                    victim.SlowUntil = Time.time + 2f;
                DealDamage(attacker, victim, damage * (1f + Bonus(TraitStat.SkillDamage)));
            }
        }

        private void DealDamage(Fighter attacker, Fighter victim, float amount)
        {
            if (!victim.Alive)
                return;

            if (attacker.Id == PlayerId)
            {
                if (firstHits.Add(victim.Id))
                    amount *= 1f + Bonus(TraitStat.FirstHitDamage);
                if (UnityEngine.Random.value < Bonus(TraitStat.CriticalChance))
                    amount *= 1.5f;
            }
            if (victim.Id == PlayerId)
                amount *= 1f - Mathf.Min(.65f, Bonus(TraitStat.DamageReduction));
            if (Time.time < victim.ShieldUntil)
            {
                float absorbed = Mathf.Min(amount, victim.Shield);
                victim.Shield -= absorbed;
                amount -= absorbed;
            }

            victim.Health = Mathf.Max(0f, victim.Health - amount);
            UpdateHealthBar(victim);
            if (victim.Alive)
                return;

            if (victim.Id == PlayerId)
            {
                StopPlayer();
                marker.gameObject.SetActive(false);
            }
            victim.Root.gameObject.SetActive(false);
            Eliminated?.Invoke(attacker.Id, victim.Id);
        }

        private void Shield(Fighter fighter, float amount)
        {
            if (fighter.Id == PlayerId)
                amount *= 1f + Bonus(TraitStat.ShieldStrength);
            fighter.Shield = Mathf.Max(Time.time < fighter.ShieldUntil ? fighter.Shield : 0f, amount);
            fighter.ShieldUntil = Time.time + 3f;
        }

        private float Bonus(TraitStat stat) => stats[(int)stat] / 100f;

        private void PlanPath(Fighter fighter, Vector3 target)
        {
            layout.FindPath(fighter.Root.position, target, fighter.Path);
            fighter.Waypoint = 0;
        }

        private void FollowPath(Fighter fighter)
        {
            if (fighter.Waypoint >= fighter.Path.Count)
            {
                AnimateMotion(fighter, false);
                return;
            }
            Vector3 target = fighter.Path[fighter.Waypoint];
            Face(fighter, target);
            float speed = Time.time < fighter.SlowUntil ? fighter.Speed * .55f : fighter.Speed;
            Vector3 next = Vector3.MoveTowards(fighter.Root.position, target, speed * Time.deltaTime);
            if (layout.CanTravel(fighter.Root.position, next))
                fighter.Root.position = next;
            if ((fighter.Root.position - target).sqrMagnitude < .0009f)
                fighter.Waypoint++;
            AnimateMotion(fighter, true);
        }

        private static void AnimateMotion(Fighter fighter, bool moving)
        {
            float lift = moving ? .07f : .015f;
            fighter.Body.localPosition = Vector3.up * (Mathf.Sin(Time.time * 17f + fighter.Id) * lift);
        }

        private void Dash(Fighter player, Vector3 aim, float range)
        {
            Face(player, aim);
            player.Root.position = layout.DashEnd(player.Root.position, aim, range);
            player.Path.Clear();
            player.Waypoint = 0;
        }

        private Vector3 WithinReach(Fighter fighter, Vector3 aim, float reach)
        {
            return layout.DashEnd(fighter.Root.position, aim, reach);
        }

        private static void Face(Fighter fighter, Vector3 point)
        {
            Vector3 heading = point - fighter.Root.position;
            heading.y = 0f;
            if (heading.sqrMagnitude > .004f)
                fighter.Body.rotation = Quaternion.LookRotation(heading);
        }

        private void SetHero(Fighter fighter, ArenaHero hero, float healthScale, float speedScale)
        {
            fighter.MaxHealth = Mathf.Round(hero.Health * healthScale);
            fighter.Speed = hero.Speed * speedScale;
            fighter.Root.name = hero.Name + (fighter.Id == PlayerId ? " (Player)" : " (Bot)");
            float silhouette = Mathf.Lerp(.85f, 1.15f, Mathf.InverseLerp(88f, 128f, hero.Health));
            fighter.Body.localScale = new Vector3(silhouette, .94f + (silhouette - .85f) * .35f, silhouette);
            Tint(fighter.Helmet, hero.Accent);
            Tint(fighter.Weapon, hero.Accent);
            SpawnForRound(fighter);
        }

        private void SpawnForRound(Fighter fighter)
        {
            fighter.Health = fighter.MaxHealth;
            fighter.Shield = 0f;
            fighter.SlowUntil = 0f;
            fighter.AttackAt = 0f;
            fighter.RepathAt = 0f;
            fighter.Waypoint = 0;
            fighter.Path.Clear();
            fighter.Root.position = fighter.Spawn;
            fighter.Root.gameObject.SetActive(true);
            Face(fighter, Vector3.zero);
            UpdateHealthBar(fighter);
        }

        private static void UpdateHealthBar(Fighter fighter)
        {
            float ratio = fighter.MaxHealth > 0f ? fighter.Health / fighter.MaxHealth : 0f;
            fighter.HealthBar.localScale = new Vector3(1f * ratio, .075f, .025f);
            fighter.HealthBar.localPosition = new Vector3((ratio - 1f) * .5f, 0f, -.017f);
        }

        private void BuildFloor()
        {
            var stone = new Color32(54, 74, 80, 255);
            var trim = new Color32(92, 112, 119, 255);
            var metal = new Color32(33, 49, 58, 255);
            Shape(PrimitiveType.Cube, "Arena Foundation", world, new Vector3(0f, -.4f, 0f), new Vector3(30.05f, .76f, 18.95f), metal);
            for (int x = -7; x <= 7; x++)
                for (int z = -4; z <= 4; z++)
                {
                    Color tile = ((x + z) & 1) == 0 ? stone : new Color32(59, 80, 87, 255);
                    if (Mathf.Abs(z) >= 3)
                        tile = ((x + z) & 1) == 0 ? new Color32(39, 57, 67, 255) : new Color32(45, 65, 75, 255);
                    Shape(PrimitiveType.Cube, "Floor Tile", world, new Vector3(x * 1.93f, -.085f, z * 2f),
                        new Vector3(1.914f, .16f, 1.984f), tile);
                }

            Shape(PrimitiveType.Cylinder, "Center Court", world, new Vector3(0f, .002f, 0f), new Vector3(7.8f, .014f, 7.8f), trim);
            Shape(PrimitiveType.Cylinder, "Center Court Inlay", world, new Vector3(0f, .026f, 0f), new Vector3(7.58f, .012f, 7.58f), stone);
            Shape(PrimitiveType.Cube, "Center Stripe", world, new Vector3(0f, .039f, 0f), new Vector3(.11f, .014f, 7.05f), trim);
            foreach (Rect cover in layout.Cover)
            {
                Vector2 center = cover.center;
                Shape(PrimitiveType.Cube, "Flank Cover", world, new Vector3(center.x, .55f, center.y),
                    new Vector3(cover.width, 1.1f, cover.height), metal);
                Shape(PrimitiveType.Cube, "Cover Cap", world, new Vector3(center.x, 1.12f, center.y),
                    new Vector3(cover.width - .1f, .15f, cover.height - .1f), trim);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Color teamColor = side < 0 ? blue : red;
                Team team = side < 0 ? Team.Blue : Team.Red;
                Shape(PrimitiveType.Cube, "Base Deck", world, new Vector3(11f * side, .012f, 0f),
                    new Vector3(5.7f, .026f, 9.6f), metal);
                Shape(PrimitiveType.Cube, "Base Boundary", world, new Vector3(14.58f * side, .25f, 0f),
                    new Vector3(.17f, .36f, 18.2f), teamColor);
                for (int slot = 0; slot < TeamSize; slot++)
                    Shape(PrimitiveType.Cylinder, "Spawn Pad", world, ArenaLayout.Spawn(team, slot) + Vector3.up * .036f,
                        new Vector3(1.65f, .025f, 1.65f), teamColor);
                for (int flank = -1; flank <= 1; flank += 2)
                {
                    Shape(PrimitiveType.Cube, "Flank Lane Stripe", world, new Vector3(7.15f * side, .01f, 6.65f * flank),
                        new Vector3(13.45f, .015f, .12f), teamColor);
                    Shape(PrimitiveType.Cube, "Corner Pillar", world, new Vector3(14.54f * side, .67f, 9.16f * flank),
                        new Vector3(.72f, 1.34f, .72f), trim);
                }
            }
            for (int side = -1; side <= 1; side += 2)
                Shape(PrimitiveType.Cube, "Outer Rail", world, new Vector3(0f, .15f, side * 9.2f),
                    new Vector3(29.5f, .32f, .23f), trim);
        }

        private Fighter CreateFighter(int id, Team team, Vector3 spawn)
        {
            Color color = team == Team.Blue ? blue : red;
            var root = new GameObject(id == PlayerId ? "Player Hero" : $"Arena Bot {id}").transform;
            root.SetParent(world, false);
            root.localPosition = spawn;
            var body = new GameObject("Hero Body").transform;
            body.SetParent(root, false);
            Shape(PrimitiveType.Capsule, "Armor", body, new Vector3(0f, .62f, 0f), new Vector3(.74f, .63f, .74f), color);
            var helmet = Shape(PrimitiveType.Sphere, "Helmet", body, new Vector3(0f, 1.19f, .04f), new Vector3(.54f, .44f, .54f), color * .8f);
            var blade = Shape(PrimitiveType.Cube, "Weapon", body, new Vector3(.46f, .59f, .28f), new Vector3(.13f, .15f, .8f), Color.white);
            blade.localRotation = Quaternion.Euler(-24f, -20f, 0f);
            if (id == PlayerId)
                Shape(PrimitiveType.Cylinder, "Player Marker", root, Vector3.up * .029f, new Vector3(1.05f, .025f, 1.05f), Color.white);

            var bar = new GameObject("Health Bar").transform;
            bar.SetParent(root, false);
            bar.localPosition = new Vector3(0f, 1.58f, 0f);
            bar.rotation = view.transform.rotation;
            Shape(PrimitiveType.Cube, "Health Background", bar, Vector3.zero, new Vector3(1.04f, .099f, .035f), new Color32(14, 20, 29, 255));
            Transform fill = Shape(PrimitiveType.Cube, "Health Fill", bar, Vector3.zero, Vector3.one, color);
            return new Fighter
            {
                Id = id, Team = team, Spawn = spawn, Root = root, Body = body, HealthBar = fill,
                Helmet = helmet.GetComponent<Renderer>(), Weapon = blade.GetComponent<Renderer>()
            };
        }

        private void ShowArea(Vector3 center, float radius, Color color)
        {
            effect.position = center + Vector3.up * .065f;
            effect.localScale = new Vector3(radius * 2f, .018f, radius * 2f);
            Tint(effect.GetComponent<Renderer>(), color);
            effect.gameObject.SetActive(true);
            hideEffectAt = Time.time + .22f;
        }

        private LineRenderer CreateOutline(string name)
        {
            var outline = new GameObject(name).AddComponent<LineRenderer>();
            outline.transform.SetParent(world, false);
            outline.sharedMaterial = arenaMaterial;
            outline.useWorldSpace = false;
            outline.loop = true;
            outline.widthMultiplier = .045f;
            outline.positionCount = 48;
            outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outline.receiveShadows = false;
            for (int i = 0; i < outline.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / outline.positionCount;
                outline.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
            }
            return outline;
        }

        private void PositionOutline(LineRenderer outline, Vector3 point, float radius, Color color)
        {
            outline.transform.position = point + Vector3.up * .07f;
            outline.transform.localScale = Vector3.one * radius;
            Tint(outline, color);
            outline.enabled = true;
        }

        private Transform Shape(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            shape.GetComponent<Collider>().enabled = false;
            Renderer renderer = shape.GetComponent<Renderer>();
            renderer.sharedMaterial = arenaMaterial;
            Tint(renderer, color);
            return shape.transform;
        }

        private void Tint(Renderer renderer, Color color)
        {
            colors.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(colors);
        }

        private sealed class Fighter
        {
            public int Id;
            public Team Team;
            public Vector3 Spawn;
            public Transform Root;
            public Transform Body;
            public Transform HealthBar;
            public Renderer Helmet;
            public Renderer Weapon;
            public readonly List<Vector3> Path = new List<Vector3>();
            public int Waypoint;
            public float RepathAt;
            public float Health;
            public float MaxHealth;
            public float Speed;
            public float AttackAt;
            public float SlowUntil;
            public float Shield;
            public float ShieldUntil;
            public bool Alive => Health > 0f;
        }
    }
}
