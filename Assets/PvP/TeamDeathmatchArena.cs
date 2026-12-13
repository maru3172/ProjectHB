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
        private readonly float[,] observedCombat = new float[2, (int)TraitFocus.Recovery + 1];
        private readonly float[] baseCooldowns = { 3f, 7f, 5f, 12f };
        private readonly Plane ground = new Plane(Vector3.up, Vector3.zero);
        private readonly Color blue = new Color32(74, 182, 244, 255);
        private readonly Color red = new Color32(252, 115, 101, 255);
        private Camera view;
        private Transform world;
        private Transform marker;
        private Transform effect;
        private LineRenderer rangeOutline;
        private LineRenderer aimOutline;
        private LineRenderer skillTargetOutline;
        private MaterialPropertyBlock colors;
        private MatchProgression progression;
        private int[] variants;
        private ArenaHero playerHero;
        private SkillSlot? pendingSkill;
        private bool pendingAttack;
        private bool attackOrder;
        private bool seekAlongPath;
        private Fighter attackTarget;
        private Fighter confirmedSkillTarget;
        private float skillTargetUntil;
        private Vector3 attackDestination;
        private float hideMarkerAt;
        private float hideEffectAt;
        private string traitFeedback;
        private float traitFeedbackUntil;

        public event Action<int, int> Eliminated;
        public Func<Vector2, bool> PointerOverHud { private get; set; }
        public bool IsFighting { get; private set; }
        public SkillSlot? PendingSkill => pendingSkill;
        public Vector3 PlayerPosition => fighters[0].Root.position;
        public int PlayerHealth => Mathf.CeilToInt(fighters[0].Health);
        public int PlayerMaxHealth => Mathf.RoundToInt(fighters[0].MaxHealth);
        public bool PlayerAlive => fighters[0].Alive;
        public TraitOffer PlayerTraitAction => TraitAction(fighters[0]);
        public float PlayerTraitCooldown => fighters[0].ConsumableUsed || fighters[0].Build?.RoundConsumable == null
            ? Mathf.Max(0f, fighters[0].TraitActionAt - Time.time) : 0f;
        public string PlayerTraitFeedback => Time.time < traitFeedbackUntil ? traitFeedback : null;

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
            skillTargetOutline = CreateOutline("Skill Target");
            skillTargetOutline.widthMultiplier = .085f;
            EndCombat();
        }

        private void LateUpdate()
        {
            view.orthographicSize = Mathf.Max(12.6f, (ArenaLayout.HalfWidth + 1.1f) / view.aspect);
        }

        private void OnDestroy()
        {
            if (world != null)
                Destroy(world.gameObject);
        }

        public static Team TeamAt(int slot) => slot < TeamSize ? Team.Blue : Team.Red;

        public TraitFocus GetCombatFocus(Team team)
        {
            TraitFocus focus = TraitFocus.Neutral;
            float highest = 0f;
            for (int index = (int)TraitFocus.Burst; index <= (int)TraitFocus.Recovery; index++)
            {
                float score = observedCombat[(int)team, index];
                if (score <= highest)
                    continue;
                highest = score;
                focus = (TraitFocus)index;
            }
            return focus;
        }

        public void PrepareRound(MatchProgression[] builds, int[] equippedVariants, ArenaHero[] lineup)
        {
            EndCombat();
            progression = builds[0];
            variants = equippedVariants;
            playerHero = lineup[0];
            traitFeedbackUntil = 0f;
            Array.Clear(cooldownEnds, 0, cooldownEnds.Length);
            Array.Clear(observedCombat, 0, observedCombat.Length);
            for (int i = 0; i < fighters.Length; i++)
            {
                Fighter fighter = fighters[i];
                fighter.Build = builds[i];
                SetHero(fighter, lineup[i], i == 0 ? 1f : .88f, i == 0 ? 1f : .85f);
                ApplyTraitStats(fighter);
            }
        }

        public void BeginCombat()
        {
            foreach (Fighter fighter in fighters)
                ApplyTraitStats(fighter);
            IsFighting = true;
        }

        private static void ApplyTraitStats(Fighter fighter)
        {
            Array.Clear(fighter.TraitValues, 0, fighter.TraitValues.Length);
            TraitDefinition linePassive = fighter.Build.Line.IntrinsicPassive;
            fighter.TraitValues[(int)linePassive.Stat] = linePassive.BaseValue;
            foreach (TraitPassiveOption passive in fighter.Build.Passives)
                fighter.TraitValues[(int)passive.Trait.Stat] += passive.Trait.BaseValue;
            foreach (TraitOffer selected in fighter.Build.SelectedTraits)
                if (selected.Trait.Use == TraitUse.Passive)
                    fighter.TraitValues[(int)selected.Trait.Stat] += selected.Value;

            float maxHealth = Mathf.Round(fighter.BaseHealth * (1f + Bonus(fighter, TraitStat.MaxHealth)));
            if (fighter.Alive)
                fighter.Health = Mathf.Clamp(fighter.Health + maxHealth - fighter.MaxHealth, 0f, maxHealth);
            fighter.MaxHealth = maxHealth;
            fighter.Speed = fighter.BaseSpeed * (1f + Bonus(fighter, TraitStat.MoveSpeed));
            UpdateHealthBar(fighter);
        }

        public bool TryUsePlayerTrait() => TryUseTrait(fighters[0]);

        private static TraitOffer TraitAction(Fighter fighter)
        {
            return !fighter.ConsumableUsed && fighter.Build?.RoundConsumable != null
                ? fighter.Build.RoundConsumable : fighter.Build?.ActiveTrait;
        }

        private bool TryUseTrait(Fighter fighter)
        {
            TraitOffer action = TraitAction(fighter);
            if (!IsFighting || !fighter.Alive || action == null)
                return false;

            float power = action.Value / 100f;
            if (action.Trait.Use == TraitUse.Consumable)
            {
                if (fighter.Health >= fighter.MaxHealth)
                    return false;
                fighter.ConsumableUsed = true;
                Heal(fighter, fighter.MaxHealth * Mathf.Min(.65f, power));
            }
            else
            {
                if (Time.time < fighter.TraitActionAt)
                    return false;
                fighter.TraitActionAt = Time.time + 12f;
                fighter.SlowUntil = 0f;
                if (action.Trait.Stat == TraitStat.ActiveWard)
                {
                    GrantTraitWard(fighter, power);
                    Fighter ally = NearbyAlly(fighter);
                    if (ally != null)
                    {
                        ally.SlowUntil = 0f;
                        GrantTraitWard(ally, power);
                    }
                }
                else if (action.Trait.Stat == TraitStat.ActiveSprint)
                {
                    fighter.SprintPower = Mathf.Min(.60f, power);
                    fighter.SprintUntil = Time.time + 2f;
                }
            }

            ShowArea(fighter.Root.position, 1.15f, fighter.Team == Team.Blue ? blue : red);
            Feedback(fighter, action.Trait.Name);
            return true;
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
            CancelAim();
            fighters[0].Path.Clear();
            fighters[0].Waypoint = 0;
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
                (1f - Mathf.Min(.55f, Bonus(player, TraitStat.CooldownReduction)));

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
                        Heal(player, 32f * power);
                    else
                        Shield(player, 36f * power);
                    TryShareWard(player);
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
                UpdateReentry(fighter);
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
                    CancelAim();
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
                if (keyboard.fKey.wasPressedThisFrame)
                    TryUsePlayerTrait();
            }

            aimOutline.enabled = false;
            skillTargetOutline.enabled = false;
            var mouse = Mouse.current;
            if (mouse == null)
                return;

            bool rightPressed = mouse.rightButton.wasPressedThisFrame;
            if (rightPressed && pendingSkill.HasValue)
                CancelAim();

            Vector2 screenPosition = mouse.position.ReadValue();
            if (PointerOverHud?.Invoke(screenPosition) == true)
                return;

            Ray ray = view.ScreenPointToRay(screenPosition);
            if (!ground.Raycast(ray, out float distance))
                return;

            Vector3 aim = ray.GetPoint(distance);
            if (rightPressed)
            {
                if (FindEnemy(player, aim, 1.05f) != null)
                    OrderAttackMove(aim);
                else
                    MovePlayer(aim);
            }
            Fighter hoveredEnemy = pendingSkill.HasValue ? FindHoveredEnemy(player, ray) : null;
            Vector3 skillAim = hoveredEnemy?.Root.position ?? aim;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (pendingSkill.HasValue && TryUseSkill(pendingSkill.Value, skillAim))
                {
                    CancelAim();
                    confirmedSkillTarget = hoveredEnemy;
                    skillTargetUntil = Time.time + .35f;
                }
                else if (pendingAttack)
                    OrderAttackMove(aim);
            }
            DrawAim(skillAim, hoveredEnemy);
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
            skillTargetOutline.enabled = false;
            confirmedSkillTarget = null;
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

        private Fighter FindHoveredEnemy(Fighter player, Ray ray)
        {
            Fighter nearest = null;
            float bestDistance = float.PositiveInfinity;
            foreach (Fighter candidate in fighters)
            {
                if (!candidate.Alive)
                    continue;
                Bounds bounds = candidate.Armor.bounds;
                bounds.Encapsulate(candidate.Helmet.bounds);
                bounds.Expand(.12f);
                if (!bounds.IntersectRay(ray, out float distance) || distance >= bestDistance)
                    continue;
                nearest = candidate;
                bestDistance = distance;
            }
            return nearest != null && nearest.Team != player.Team ? nearest : null;
        }

        private void DrawAim(Vector3 aim, Fighter hoveredEnemy)
        {
            if (confirmedSkillTarget != null)
            {
                if (confirmedSkillTarget.Alive && Time.time < skillTargetUntil)
                    PositionOutline(skillTargetOutline, confirmedSkillTarget.Root.position, .83f, Color.white, .12f);
                else
                    confirmedSkillTarget = null;
            }

            if (!pendingSkill.HasValue && !pendingAttack)
                return;
            Vector3 player = fighters[0].Root.position;
            float range = pendingSkill.HasValue ? TargetRange(pendingSkill.Value) : AttackRange;
            bool valid = pendingAttack || IsWithinTargetRange(player, aim, range);
            PositionOutline(rangeOutline, player, range, new Color32(159, 233, 228, 255));
            if (hoveredEnemy == null)
                PositionOutline(aimOutline, layout.Constrain(aim), pendingAttack ? .42f : .65f, valid ? blue : red);
            else if (valid)
                PositionOutline(skillTargetOutline, hoveredEnemy.Root.position, .83f, new Color32(255, 209, 110, 255), .12f);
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
            if (fighter.OpeningRoute)
            {
                var approach = new Vector3(0f, 0f, fighter.Spawn.z);
                if ((fighter.Root.position - approach).sqrMagnitude > 1f &&
                    FindEnemy(fighter, fighter.Root.position, 3.8f) == null)
                {
                    if (fighter.Waypoint >= fighter.Path.Count)
                        PlanPath(fighter, approach);
                    FollowPath(fighter);
                    return;
                }
                fighter.OpeningRoute = false;
                fighter.RepathAt = 0f;
            }

            Fighter target = FindEnemy(fighter, fighter.Root.position, float.PositiveInfinity);
            if (target == null)
                return;

            float distance = Vector3.Distance(fighter.Root.position, target.Root.position);
            if (fighter.Health <= fighter.MaxHealth * .55f)
                TryUseTrait(fighter);
            if (Time.time >= fighter.BotWardAt && TryShareWard(fighter, true))
                fighter.BotWardAt = Time.time + 7f;
            if (distance <= 2.5f && Time.time >= fighter.BotSkillAt &&
                layout.CanTravel(fighter.Root.position, target.Root.position, 0f))
            {
                fighter.BotSkillAt = Time.time + 5f * (1f - Mathf.Min(.5f, Bonus(fighter, TraitStat.CooldownReduction)));
                HitArea(fighter, target.Root.position, .8f, 10f + 2f * fighter.Build.GetSkillLevel(SkillSlot.Q));
                if (!IsFighting || !target.Alive)
                    return;
            }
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
            if (Time.time < attacker.FollowUpUntil)
            {
                damage *= 1f + Mathf.Min(1f, Bonus(attacker, TraitStat.FollowUpDamage));
                attacker.FollowUpUntil = 0f;
                Feedback(attacker, "연속 타격");
            }
            float slow = Bonus(attacker, TraitStat.PursuitSlow);
            if (slow > 0f)
                ApplySlow(attacker, victim, slow, 1f);
            DealDamage(attacker, victim, damage);
            return true;
        }

        private void HitArea(Fighter attacker, Vector3 center, float radius, float damage, bool slow = false)
        {
            ShowArea(center, radius, attacker.Team == Team.Blue ? blue : red);
            foreach (Fighter victim in fighters)
            {
                if (!IsFighting)
                    break;
                if (!victim.Alive || victim.Team == attacker.Team || (victim.Root.position - center).sqrMagnitude > radius * radius ||
                    !layout.CanTravel(center, victim.Root.position, 0f))
                    continue;

                if (slow)
                    ApplySlow(attacker, victim, .45f, 2f);
                if (Bonus(attacker, TraitStat.FollowUpDamage) > 0f)
                    attacker.FollowUpUntil = Time.time + 2f;
                if (Bonus(attacker, TraitStat.Reentry) > 0f && Time.time >= attacker.ReentryUntil)
                {
                    attacker.ReentryTarget = victim;
                    attacker.ReentryDistance = Mathf.Max(3.2f, Vector3.Distance(attacker.Root.position, victim.Root.position) + 1.5f);
                    attacker.ReentryUntil = Time.time + 5f;
                }
                DealDamage(attacker, victim, damage * (1f + Bonus(attacker, TraitStat.SkillDamage)));
            }
        }

        private void DealDamage(Fighter attacker, Fighter victim, float amount)
        {
            if (!victim.Alive)
                return;

            if (attacker.FirstHits.Add(victim.Id))
                amount *= 1f + Bonus(attacker, TraitStat.FirstHitDamage);
            if (UnityEngine.Random.value < Bonus(attacker, TraitStat.CriticalChance))
                amount *= 1.5f;
            amount *= 1f - Mathf.Min(.65f, Bonus(victim, TraitStat.DamageReduction));
            float opening = Bonus(victim, TraitStat.OpeningShield);
            if (!victim.OpeningShieldUsed && opening > 0f)
            {
                victim.OpeningShieldUsed = true;
                GrantTraitWard(victim, opening);
                Feedback(victim, "피격 방벽");
            }
            float antiHeal = Bonus(attacker, TraitStat.HealingReduction);
            if (antiHeal > 0f)
            {
                victim.HealingCut = Mathf.Max(Time.time < victim.HealingCutUntil ? victim.HealingCut : 0f, antiHeal);
                victim.HealingCutUntil = Time.time + 3f;
            }
            if (Time.time < victim.ShieldUntil)
            {
                float absorbed = Mathf.Min(amount, victim.Shield);
                victim.Shield -= absorbed;
                amount -= absorbed;
                observedCombat[(int)victim.Team, (int)TraitFocus.Guard] += absorbed / victim.MaxHealth;
            }

            float healthLost = Mathf.Min(victim.Health, amount) / victim.MaxHealth;
            if (healthLost >= .25f)
                observedCombat[(int)attacker.Team, (int)TraitFocus.Burst] += healthLost;
            victim.Health = Mathf.Max(0f, victim.Health - amount);
            float recovery = Bonus(victim, TraitStat.LowHealthRecovery);
            if (victim.Alive && victim.Health <= victim.MaxHealth * .35f && recovery > 0f && !victim.RecoveryUsed)
            {
                victim.RecoveryUsed = true;
                Heal(victim, victim.MaxHealth * Mathf.Min(.65f, recovery));
                Feedback(victim, "응급 회복");
            }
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

        private static void Shield(Fighter fighter, float amount)
        {
            amount *= 1f + Bonus(fighter, TraitStat.ShieldStrength);
            fighter.Shield = Mathf.Max(Time.time < fighter.ShieldUntil ? fighter.Shield : 0f, amount);
            fighter.ShieldUntil = Time.time + 3f;
            fighter.ShieldVisual.gameObject.SetActive(true);
        }

        private static void GrantTraitWard(Fighter fighter, float ratio) =>
            Shield(fighter, fighter.MaxHealth * Mathf.Min(.65f, ratio));

        private bool TryShareWard(Fighter fighter, bool injuredOnly = false)
        {
            float ratio = Bonus(fighter, TraitStat.SharedWard);
            if (ratio <= 0f)
                return false;
            Fighter ally = NearbyAlly(fighter);
            if (ally == null || (injuredOnly && ally.Health > ally.MaxHealth * .75f))
                return false;
            GrantTraitWard(ally, ratio);
            Feedback(fighter, "아군 방벽");
            return true;
        }

        private Fighter NearbyAlly(Fighter fighter)
        {
            Fighter best = null;
            float bestRatio = float.PositiveInfinity;
            foreach (Fighter ally in fighters)
            {
                if (ally == fighter || !ally.Alive || ally.Team != fighter.Team ||
                    (fighter.Root.position - ally.Root.position).sqrMagnitude > 16f ||
                    !layout.CanTravel(fighter.Root.position, ally.Root.position, 0f))
                    continue;
                float ratio = ally.Health / ally.MaxHealth;
                if (ratio >= bestRatio)
                    continue;
                best = ally;
                bestRatio = ratio;
            }
            return best;
        }

        private void Heal(Fighter fighter, float amount)
        {
            float reduction = Time.time < fighter.HealingCutUntil ? Mathf.Min(.65f, fighter.HealingCut) : 0f;
            float healing = amount * (1f + Bonus(fighter, TraitStat.HealingReceived)) * (1f - reduction);
            float recovered = Mathf.Min(fighter.MaxHealth - fighter.Health, healing);
            fighter.Health += recovered;
            observedCombat[(int)fighter.Team, (int)TraitFocus.Recovery] += recovered / fighter.MaxHealth;
            UpdateHealthBar(fighter);
        }

        private void ApplySlow(Fighter attacker, Fighter fighter, float strength, float duration)
        {
            fighter.SlowPower = Mathf.Max(Time.time < fighter.SlowUntil ? fighter.SlowPower : 0f, strength);
            float previousDuration = Mathf.Max(0f, fighter.SlowUntil - Time.time);
            fighter.SlowUntil = Mathf.Max(fighter.SlowUntil, Time.time + duration);
            observedCombat[(int)attacker.Team, (int)TraitFocus.Pursuit] += Mathf.Max(0f, duration - previousDuration) * strength * .25f;
        }

        private void UpdateReentry(Fighter fighter)
        {
            if (fighter.ShieldVisual.gameObject.activeSelf && (fighter.Shield <= 0f || Time.time >= fighter.ShieldUntil))
                fighter.ShieldVisual.gameObject.SetActive(false);
            if (fighter.ReentryTarget == null || Time.time >= fighter.ReentryUntil || !fighter.ReentryTarget.Alive ||
                (fighter.Root.position - fighter.ReentryTarget.Root.position).sqrMagnitude < fighter.ReentryDistance * fighter.ReentryDistance)
                return;
            fighter.ReentryTarget = null;
            fighter.ReentryUntil = 0f;
            float factor = 1f - Mathf.Min(.60f, Bonus(fighter, TraitStat.Reentry));
            if (fighter.Id == PlayerId)
            {
                cooldownEnds[(int)SkillSlot.Q] = Mathf.Lerp(Time.time, Mathf.Max(Time.time, cooldownEnds[(int)SkillSlot.Q]), factor);
                cooldownEnds[(int)SkillSlot.E] = Mathf.Lerp(Time.time, Mathf.Max(Time.time, cooldownEnds[(int)SkillSlot.E]), factor);
            }
            else
                fighter.BotSkillAt = Mathf.Lerp(Time.time, Mathf.Max(Time.time, fighter.BotSkillAt), factor);
            Feedback(fighter, "재진입");
        }

        private void Feedback(Fighter fighter, string message)
        {
            if (fighter.Id != PlayerId)
                return;
            traitFeedback = message;
            traitFeedbackUntil = Time.time + 1.6f;
        }

        private static float Bonus(Fighter fighter, TraitStat stat) => fighter.TraitValues[(int)stat] / 100f;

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
            float slow = Time.time < fighter.SlowUntil ? Mathf.Min(.60f, fighter.SlowPower) : 0f;
            float sprint = Time.time < fighter.SprintUntil ? fighter.SprintPower : 0f;
            float speed = fighter.Speed * (1f - slow) * (1f + sprint);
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
            bool wasMoving = player.Waypoint < player.Path.Count;
            Vector3 destination = wasMoving ? player.Path[^1] : player.Root.position;
            Face(player, aim);
            player.Root.position = layout.DashEnd(player.Root.position, aim, range);
            if (wasMoving)
                PlanPath(player, destination);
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
            fighter.BaseHealth = Mathf.Round(hero.Health * healthScale);
            fighter.BaseSpeed = hero.Speed * speedScale;
            fighter.MaxHealth = fighter.BaseHealth;
            fighter.Speed = fighter.BaseSpeed;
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
            fighter.SprintUntil = 0f;
            fighter.HealingCutUntil = 0f;
            fighter.FollowUpUntil = 0f;
            fighter.ReentryUntil = 0f;
            fighter.ReentryTarget = null;
            fighter.OpeningShieldUsed = false;
            fighter.RecoveryUsed = false;
            fighter.ConsumableUsed = false;
            fighter.TraitActionAt = 0f;
            fighter.BotSkillAt = 0f;
            fighter.BotWardAt = 0f;
            fighter.OpeningRoute = true;
            fighter.FirstHits.Clear();
            fighter.ShieldVisual.gameObject.SetActive(false);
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
            float width = ArenaLayout.HalfWidth * 2f;
            float depth = ArenaLayout.HalfDepth * 2f;
            Shape(PrimitiveType.Cube, "Arena Foundation", world, new Vector3(0f, -.4f, 0f),
                new Vector3(width + 1f, .76f, depth + .9f), metal);
            int halfColumns = Mathf.FloorToInt(ArenaLayout.HalfWidth / 2f);
            int halfRows = Mathf.FloorToInt((ArenaLayout.HalfDepth - 1f) / 2f);
            for (int x = -halfColumns; x <= halfColumns; x++)
                for (int z = -halfRows; z <= halfRows; z++)
                {
                    Color tile = ((x + z) & 1) == 0 ? stone : new Color32(59, 80, 87, 255);
                    if (Mathf.Abs(z) >= 4)
                        tile = ((x + z) & 1) == 0 ? new Color32(47, 71, 78, 255) : new Color32(52, 78, 84, 255);
                    Shape(PrimitiveType.Cube, "Floor Tile", world, new Vector3(x * 2f, -.085f, z * 2f),
                        new Vector3(1.98f, .16f, 1.98f), tile);
                }

            Shape(PrimitiveType.Cylinder, "Center Court", world, new Vector3(0f, .002f, 0f),
                new Vector3(10.2f, .014f, 8.2f), trim);
            Shape(PrimitiveType.Cylinder, "Center Court Inlay", world, new Vector3(0f, .026f, 0f),
                new Vector3(9.98f, .012f, 7.98f), stone);
            Shape(PrimitiveType.Cube, "Center Stripe", world, new Vector3(0f, .039f, 0f),
                new Vector3(.11f, .014f, 7.6f), trim);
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
                Shape(PrimitiveType.Cube, "Base Deck", world, new Vector3(15.75f * side, .012f, 0f),
                    new Vector3(6.8f, .026f, 20.6f), metal);
                Shape(PrimitiveType.Cube, "Base Boundary", world, new Vector3((ArenaLayout.HalfWidth + .08f) * side, .25f, 0f),
                    new Vector3(.17f, .36f, depth + .2f), teamColor);
                for (int slot = 0; slot < TeamSize; slot++)
                    Shape(PrimitiveType.Cylinder, "Spawn Pad", world, ArenaLayout.Spawn(team, slot) + Vector3.up * .036f,
                        new Vector3(1.65f, .025f, 1.65f), teamColor);
                for (int flank = -1; flank <= 1; flank += 2)
                {
                    Shape(PrimitiveType.Cube, "Flank Lane Stripe", world,
                        new Vector3(8.95f * side, .03f, (ArenaLayout.FlankDepth + 2.1f) * flank),
                        new Vector3(17.1f, .015f, .12f), teamColor);
                    Shape(PrimitiveType.Cube, "Corner Pillar", world,
                        new Vector3((ArenaLayout.HalfWidth + .04f) * side, .67f, (ArenaLayout.HalfDepth + .16f) * flank),
                        new Vector3(.72f, 1.34f, .72f), trim);
                }
            }
            for (int side = -1; side <= 1; side += 2)
                Shape(PrimitiveType.Cube, "Outer Rail", world,
                    new Vector3(0f, .15f, side * (ArenaLayout.HalfDepth + .2f)),
                    new Vector3(width + .5f, .32f, .23f), trim);
        }

        private Fighter CreateFighter(int id, Team team, Vector3 spawn)
        {
            Color color = team == Team.Blue ? blue : red;
            var root = new GameObject(id == PlayerId ? "Player Hero" : $"Arena Bot {id}").transform;
            root.SetParent(world, false);
            root.localPosition = spawn;
            var body = new GameObject("Hero Body").transform;
            body.SetParent(root, false);
            var armor = Shape(PrimitiveType.Capsule, "Armor", body, new Vector3(0f, .62f, 0f), new Vector3(.74f, .63f, .74f), color);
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
            Transform shield = Shape(PrimitiveType.Cylinder, "Trait Shield", root, Vector3.up * .048f,
                new Vector3(1.32f, .02f, 1.32f), new Color32(129, 227, 233, 255));
            shield.gameObject.SetActive(false);
            return new Fighter
            {
                Id = id, Team = team, Spawn = spawn, Root = root, Body = body, HealthBar = fill,
                Armor = armor.GetComponent<Renderer>(), Helmet = helmet.GetComponent<Renderer>(),
                Weapon = blade.GetComponent<Renderer>(), ShieldVisual = shield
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

        private void PositionOutline(LineRenderer outline, Vector3 point, float radius, Color color, float height = .07f)
        {
            outline.transform.position = point + Vector3.up * height;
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
            public Renderer Armor;
            public Renderer Helmet;
            public Renderer Weapon;
            public Transform ShieldVisual;
            public MatchProgression Build;
            public readonly int[] TraitValues = new int[Enum.GetValues(typeof(TraitStat)).Length];
            public readonly HashSet<int> FirstHits = new HashSet<int>();
            public readonly List<Vector3> Path = new List<Vector3>();
            public int Waypoint;
            public float RepathAt;
            public float Health;
            public float BaseHealth;
            public float BaseSpeed;
            public float MaxHealth;
            public float Speed;
            public float AttackAt;
            public float SlowUntil;
            public float SlowPower;
            public float Shield;
            public float ShieldUntil;
            public float SprintPower;
            public float SprintUntil;
            public float HealingCutUntil;
            public float HealingCut;
            public float FollowUpUntil;
            public float ReentryUntil;
            public float ReentryDistance;
            public Fighter ReentryTarget;
            public bool OpeningShieldUsed;
            public bool RecoveryUsed;
            public bool ConsumableUsed;
            public float TraitActionAt;
            public float BotSkillAt;
            public float BotWardAt;
            public bool OpeningRoute;
            public bool Alive => Health > 0f;
        }
    }
}
