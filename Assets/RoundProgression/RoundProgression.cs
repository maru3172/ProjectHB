using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ProjectHB.RoundProgression
{
    public enum RoundOutcome { None, Win, Loss }
    public enum SkillSlot { Q, W, E, R }
    public enum TraitGrade { Common, Rare, Epic, Legendary, Mythic }
    public enum TraitStat
    {
        SkillDamage, CriticalChance, MoveSpeed, CooldownReduction, MaxHealth,
        DamageReduction, HealingReceived, ShieldStrength, FirstHitDamage
    }

    public sealed class TraitDefinition
    {
        public TraitDefinition(string name, string effect, int baseValue, TraitStat stat)
        {
            Name = name;
            Effect = effect;
            BaseValue = baseValue;
            Stat = stat;
        }

        public string Name { get; }
        public string Effect { get; }
        public int BaseValue { get; }
        public TraitStat Stat { get; }
    }

    public sealed class TraitLine
    {
        public TraitLine(string name, string description, int costLimit, TraitDefinition intrinsicPassive,
            TraitPassiveOption[] passives, TraitDefinition[] traits)
        {
            if (traits.Length < 4)
                throw new ArgumentException("A trait line needs at least four distinct traits.", nameof(traits));

            Name = name;
            Description = description;
            CostLimit = costLimit;
            IntrinsicPassive = intrinsicPassive ?? throw new ArgumentNullException(nameof(intrinsicPassive));
            Passives = Array.AsReadOnly((TraitPassiveOption[])passives.Clone());
            Traits = Array.AsReadOnly((TraitDefinition[])traits.Clone());
        }

        public string Name { get; }
        public string Description { get; }
        public int CostLimit { get; }
        public TraitDefinition IntrinsicPassive { get; }
        public ReadOnlyCollection<TraitPassiveOption> Passives { get; }
        public ReadOnlyCollection<TraitDefinition> Traits { get; }
    }

    public readonly struct TraitPassiveOption
    {
        public TraitPassiveOption(TraitDefinition trait, TraitGrade grade)
        {
            Trait = trait;
            Grade = grade;
        }

        public TraitDefinition Trait { get; }
        public TraitGrade Grade { get; }
        public int Cost => (int)Grade + 1;
    }

    public sealed class TraitOffer
    {
        public TraitOffer(TraitDefinition trait, TraitGrade grade, int round, int mergedValue = 0)
        {
            Trait = trait;
            Grade = grade;
            Round = round;
            Value = Math.Max(trait.BaseValue * ((int)grade + 1), mergedValue);
        }

        public TraitDefinition Trait { get; }
        public TraitGrade Grade { get; }
        public int Round { get; }
        public int Value { get; }
    }

    public readonly struct TraitGradeChances
    {
        public TraitGradeChances(int rare, int epic, int legendary, float mythic)
        {
            Rare = rare;
            Epic = epic;
            Legendary = legendary;
            Mythic = mythic;
        }

        public float Common => 100 - Rare - Epic - Legendary - Mythic;
        public int Rare { get; }
        public int Epic { get; }
        public int Legendary { get; }
        public float Mythic { get; }

        public TraitGrade Roll(Random random)
        {
            double roll = random.NextDouble() * 100;
            if (roll < Mythic)
                return TraitGrade.Mythic;
            if (roll < Mythic + Legendary)
                return TraitGrade.Legendary;
            if (roll < Mythic + Legendary + Epic)
                return TraitGrade.Epic;
            return roll < 100 - Common ? TraitGrade.Rare : TraitGrade.Common;
        }
    }

    public sealed class RoundProgression
    {
        public const int PassiveLimit = 2;
        public const int UltimateUnlockRound = 3;
        private const int FirstUpgradeRound = 2;
        private const int UpgradesPerRound = 3;
        private const int UpgradesPerSkillPerRound = 2;
        private const int BasicSkillMaxLevel = 5;
        private const int UltimateMaxLevel = 4;
        private const int LastGradeIncrease = 10;
        private readonly Random random;
        private readonly int[] skillLevels = new int[4];
        private readonly int[] skillUpgradesThisRound = new int[4];
        private readonly List<TraitOffer> offers = new List<TraitOffer>(4);
        private readonly List<TraitOffer> selectedTraits = new List<TraitOffer>();

        public RoundProgression(Random random)
        {
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            Offers = offers.AsReadOnly();
            SelectedTraits = selectedTraits.AsReadOnly();
        }

        public int Round { get; private set; }
        public TraitLine Line { get; private set; }
        public ReadOnlyCollection<TraitPassiveOption> Passives { get; private set; }
        public ReadOnlyCollection<string> Skills { get; private set; }
        public ReadOnlyCollection<TraitOffer> Offers { get; }
        public ReadOnlyCollection<TraitOffer> SelectedTraits { get; }
        public RoundOutcome PreviousOutcome { get; private set; }
        public TraitOffer SelectedOffer { get; private set; }
        public TraitOffer GrantedTrait { get; private set; }
        public int UpgradeCount { get; private set; }
        public int UpgradeLimit { get; private set; }
        public int RerollCount { get; private set; }
        private bool Finished { get; set; }
        private bool UltimateUpgradePending => (Round == UltimateUnlockRound || Round is 5 or 6 or 7) &&
            skillLevels[(int)SkillSlot.R] < UltimateMaxLevel && skillUpgradesThisRound[(int)SkillSlot.R] == 0;
        public bool CanCompleteRound => SelectedOffer != null && UpgradeCount == UpgradeLimit;
        public TraitGradeChances Chances => GetGradeChances(Round, PreviousOutcome);

        public bool TryStart(TraitLine line, IReadOnlyCollection<int> passiveIndices, IReadOnlyList<string> skills)
        {
            if (Round != 0 || line == null || passiveIndices == null || passiveIndices.Count > PassiveLimit ||
                skills == null || skills.Count != skillLevels.Length)
                return false;

            var passives = new List<TraitPassiveOption>(passiveIndices.Count);
            var usedIndices = new HashSet<int>();
            int cost = 0;
            foreach (int index in passiveIndices)
            {
                if (index < 0 || index >= line.Passives.Count || !usedIndices.Add(index))
                    return false;
                TraitPassiveOption passive = line.Passives[index];
                if ((int)passive.Grade < 0 || passive.Grade > TraitGrade.Epic)
                    return false;
                cost += passive.Cost;
                if (cost > line.CostLimit)
                    return false;
                passives.Add(passive);
            }

            var skillNames = new string[skillLevels.Length];
            for (int i = 0; i < skillNames.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(skills[i]))
                    return false;

                skillNames[i] = skills[i];
            }

            Line = line;
            Passives = passives.AsReadOnly();
            Skills = Array.AsReadOnly(skillNames);
            BeginRound(RoundOutcome.None);
            return true;
        }

        public int GetSkillLevel(SkillSlot slot)
        {
            int index = (int)slot;
            return index >= 0 && index < skillLevels.Length ? skillLevels[index] : 0;
        }

        public static int GetMaxSkillLevel(SkillSlot slot)
        {
            return slot switch
            {
                SkillSlot.Q or SkillSlot.W or SkillSlot.E => BasicSkillMaxLevel,
                SkillSlot.R => UltimateMaxLevel,
                _ => 0
            };
        }

        public bool TryUpgradeSkill(SkillSlot slot)
        {
            if (!CanUpgrade(slot))
                return false;

            skillLevels[(int)slot]++;
            skillUpgradesThisRound[(int)slot]++;
            UpgradeCount++;
            return true;
        }

        public bool CanUpgrade(SkillSlot slot)
        {
            if (Finished || UpgradeCount >= UpgradeLimit || GetSkillLevel(slot) >= GetMaxSkillLevel(slot))
                return false;

            if (slot == SkillSlot.R)
                return UltimateUpgradePending;

            int reservedPoints = UltimateUpgradePending ? 1 : 0;
            return UpgradeCount < UpgradeLimit - reservedPoints &&
                skillUpgradesThisRound[(int)slot] < UpgradesPerSkillPerRound;
        }

        public bool TryChooseTrait(TraitOffer offer)
        {
            if (Finished || SelectedOffer != null || !offers.Contains(offer))
                return false;

            SelectedOffer = offer;
            GrantedTrait = Merge(offer, true);
            selectedTraits.Add(GrantedTrait);
            return true;
        }

        public TraitOffer PreviewTrait(TraitOffer offer) => Merge(offer, false);

        private TraitOffer Merge(TraitOffer offer, bool apply)
        {
            TraitOffer result = offer;
            while (result.Grade < TraitGrade.Mythic)
            {
                int index = selectedTraits.FindIndex(owned => owned.Trait == result.Trait && owned.Grade == result.Grade);
                if (index < 0)
                    break;
                TraitOffer consumed = selectedTraits[index];
                if (apply)
                    selectedTraits.RemoveAt(index);
                result = new TraitOffer(result.Trait, result.Grade + 1, Round, consumed.Value + result.Value + 1);
            }
            return result;
        }

        public bool TryCompleteRound(RoundOutcome outcome)
        {
            if (Finished || !CanCompleteRound || (outcome != RoundOutcome.Win && outcome != RoundOutcome.Loss))
                return false;

            BeginRound(outcome);
            return true;
        }

        public bool TryReroll()
        {
            if (Finished || RerollCount == 0 || SelectedOffer != null)
                return false;

            RerollCount--;
            DrawOffers();
            return true;
        }

        public void FinishMatch()
        {
            Finished = true;
            RerollCount = 0;
        }

        public static TraitGradeChances GetGradeChances(int round, RoundOutcome previousOutcome)
        {
            int gradeIncrease = Math.Min(Math.Max(round, 1), LastGradeIncrease) - 1;
            int rare = 12 + 2 * gradeIncrease;
            int epic = 3 + 2 * gradeIncrease;
            int legendary = Math.Max(0, gradeIncrease - 1) * 2;
            float mythic = gradeIncrease >= 7 ? .5f : 0f;
            if (previousOutcome == RoundOutcome.Loss)
            {
                if (legendary > 0)
                {
                    rare += 5;
                    epic += 7;
                    legendary += 3;
                }
                else
                {
                    rare += 7;
                    epic += 8;
                }
            }

            return new TraitGradeChances(rare, epic, legendary, mythic);
        }

        private void BeginRound(RoundOutcome previousOutcome)
        {
            Round++;
            PreviousOutcome = previousOutcome;
            RerollCount += 3;
            SelectedOffer = null;
            GrantedTrait = null;
            UpgradeCount = 0;
            Array.Clear(skillUpgradesThisRound, 0, skillUpgradesThisRound.Length);

            if (Round == 1)
            {
                skillLevels[(int)SkillSlot.Q] = 1;
                skillLevels[(int)SkillSlot.W] = 1;
                skillLevels[(int)SkillSlot.E] = 1;
            }
            UpgradeLimit = GetRoundUpgradeLimit();
            DrawOffers();
        }

        private int GetRoundUpgradeLimit()
        {
            if (Round < FirstUpgradeRound)
                return 0;

            int available = UltimateUpgradePending ? 1 : 0;
            for (int i = (int)SkillSlot.Q; i <= (int)SkillSlot.E; i++)
                available += Math.Min(UpgradesPerSkillPerRound, BasicSkillMaxLevel - skillLevels[i]);

            return Math.Min(UpgradesPerRound, available);
        }

        private void DrawOffers()
        {
            offers.Clear();
            var remainingTraits = new List<TraitDefinition>(Line.Traits);
            int offerCount = PreviousOutcome == RoundOutcome.Win ? 4 : 3;
            TraitGradeChances chances = Chances;
            for (int i = 0; i < offerCount; i++)
            {
                int index = random.Next(remainingTraits.Count);
                TraitDefinition trait = remainingTraits[index];
                remainingTraits.RemoveAt(index);

                offers.Add(new TraitOffer(trait, chances.Roll(random), Round));
            }
        }
    }
}
