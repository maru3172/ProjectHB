using System;
using System.Collections;
using System.Collections.Generic;
using ProjectHB.PvP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace ProjectHB.RoundProgression
{
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RoundProgressionPrototype : MonoBehaviour
    {
        [SerializeField, Min(1)] private int killsToWinRound = 5;
        [SerializeField, Min(1)] private int totalRounds = 10;

        private const string ArenaScene = "Assets/Scenes/TeamDeathmatchArena.unity";
        private enum ScreenStage { Heroes, Loadout, Loading, Arena }

        private readonly ArenaHero[] heroes =
        {
            new ArenaHero("아렌", "전위", 122, 4.6f, new Color32(235, 167, 91, 255), .94f),
            new ArenaHero("루미", "척후", 93, 5.8f, new Color32(122, 240, 206, 255), 1f),
            new ArenaHero("세라", "수호", 111, 5f, new Color32(179, 178, 250, 255), .99f),
            new ArenaHero("카이로", "파괴자", 101, 4.9f, new Color32(251, 127, 136, 255), 1.1f),
            new ArenaHero("모라", "결투가", 99, 5.5f, new Color32(230, 160, 222, 255), 1.03f),
            new ArenaHero("제온", "추격자", 95, 5.7f, new Color32(238, 227, 109, 255), .98f),
            new ArenaHero("바룬", "중장갑", 129, 4.3f, new Color32(166, 194, 207, 255), .92f),
            new ArenaHero("니아", "지원가", 104, 5.1f, new Color32(151, 222, 127, 255), 1.07f),
            new ArenaHero("델로", "포격수", 90, 4.9f, new Color32(109, 181, 245, 255), 1.18f),
            new ArenaHero("이브", "교란자", 98, 5.6f, new Color32(191, 135, 244, 255), .99f)
        };

        private readonly TraitLine[] lines =
        {
            new TraitLine("공격", "피해와 기동력을 높입니다.", 5,
                new TraitDefinition("맹공", "스킬 피해", 3, TraitStat.SkillDamage),
                new[]
                {
                    Passive("추격", "이동 속도", 4, TraitStat.MoveSpeed, TraitGrade.Common),
                    Passive("기습", "첫 타격 피해", 8, TraitStat.FirstHitDamage, TraitGrade.Rare),
                    Passive("격파", "스킬 피해", 10, TraitStat.SkillDamage, TraitGrade.Epic),
                    Passive("난타", "치명타 확률", 10, TraitStat.CriticalChance, TraitGrade.Epic)
                },
                new[]
                {
                    new TraitDefinition("예리한 일격", "스킬 피해", 4, TraitStat.SkillDamage),
                    new TraitDefinition("틈새 포착", "치명타 확률", 3, TraitStat.CriticalChance),
                    new TraitDefinition("빠른 추격", "이동 속도", 3, TraitStat.MoveSpeed),
                    new TraitDefinition("전투 집중", "스킬 재사용 대기시간 감소", 3, TraitStat.CooldownReduction),
                    new TraitDefinition("선제 타격", "첫 타격 피해", 5, TraitStat.FirstHitDamage),
                    new TraitDefinition("질주 본능", "이동 속도", 4, TraitStat.MoveSpeed),
                    new TraitDefinition("위력 증폭", "스킬 피해", 5, TraitStat.SkillDamage),
                    new TraitDefinition("정밀 포착", "치명타 확률", 4, TraitStat.CriticalChance)
                }),
            new TraitLine("생존", "피해를 견디고 전투를 이어 갑니다.", 5,
                new TraitDefinition("불퇴", "최대 체력", 4, TraitStat.MaxHealth),
                new[]
                {
                    Passive("재정비", "받는 회복량", 6, TraitStat.HealingReceived, TraitGrade.Common),
                    Passive("불굴", "최대 체력", 8, TraitStat.MaxHealth, TraitGrade.Rare),
                    Passive("철벽", "받는 피해 감소", 9, TraitStat.DamageReduction, TraitGrade.Epic),
                    Passive("수호", "보호막 흡수량", 13, TraitStat.ShieldStrength, TraitGrade.Epic)
                },
                new[]
                {
                    new TraitDefinition("강철 의지", "최대 체력", 5, TraitStat.MaxHealth),
                    new TraitDefinition("충격 흡수", "받는 피해 감소", 3, TraitStat.DamageReduction),
                    new TraitDefinition("응급 처치", "받는 회복량", 5, TraitStat.HealingReceived),
                    new TraitDefinition("방벽 강화", "보호막 흡수량", 6, TraitStat.ShieldStrength),
                    new TraitDefinition("방어 자세", "받는 피해 감소", 4, TraitStat.DamageReduction),
                    new TraitDefinition("재생 갑주", "받는 회복량", 6, TraitStat.HealingReceived),
                    new TraitDefinition("생명력", "최대 체력", 6, TraitStat.MaxHealth),
                    new TraitDefinition("보호막 응축", "보호막 흡수량", 7, TraitStat.ShieldStrength)
                })
        };

        private readonly string[][] skillChoices =
        {
            new[] { "돌진 베기", "충격파" },
            new[] { "방패 전개", "응급 회복" },
            new[] { "회피", "감속 투척" },
            new[] { "폭풍 강타", "수호 결계" }
        };

        private readonly int[] selectedSkills = new int[4];
        private readonly List<int> selectedPassives = new List<int>(RoundProgression.PassiveLimit);
        private readonly ArenaHero[] lineup = new ArenaHero[TeamDeathmatchArena.ParticipantCount];
        private readonly VisualElement[] minimapMarkers = new VisualElement[TeamDeathmatchArena.ParticipantCount];
        private readonly VisualElement[] skillMeters = new VisualElement[4];
        private readonly Button[] upgradeButtons = new Button[4];
        private readonly string[] gradeNames = { "일반", "희귀", "영웅", "전설", "신화" };
        private readonly string[] gradeClasses = { "common", "rare", "epic", "legendary", "mythic" };
        private PanelRenderer panelRenderer;
        private FontAsset koreanFont;
        private RoundProgression progression;
        private TeamDeathmatch match;
        private TeamDeathmatchArena arena;
        private Camera lobbyCamera;
        private VisualElement arenaCommands;
        private VisualElement arenaMinimap;
        private ScreenStage stage;
        private Coroutine countdown;
        private float nextHudUpdate;
        private long eliminationId;
        private Button startButton;
        private int version = -1;
        private int selectedHero;
        private int selectedLine;

        public VisualElement Root { get; private set; }

        private void Awake()
        {
            panelRenderer = GetComponent<PanelRenderer>();
            lobbyCamera = Camera.main;
            InitializeMatch();
            string[] installedFonts = Font.GetOSInstalledFontNames();
            foreach (string family in new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" })
            {
                if (Array.IndexOf(installedFonts, family) < 0)
                    continue;

                koreanFont = FontAsset.CreateFontAsset(family, "Regular");
                if (koreanFont != null)
                    break;
            }
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        private void OnDestroy()
        {
            panelRenderer.UnregisterUIReloadCallback(OnUIReload);
            if (arena != null)
            {
                arena.Eliminated -= RecordElimination;
                arena.PointerOverHud = null;
            }
            if (koreanFont != null)
                Destroy(koreanFont);
        }

        private void Update()
        {
            if (stage == ScreenStage.Arena && Time.unscaledTime >= nextHudUpdate)
            {
                nextHudUpdate = Time.unscaledTime + .1f;
                DrawArenaHud();
            }
            if (stage == ScreenStage.Arena)
                ReadUpgradeInput();
        }

        private void OnUIReload(PanelRenderer renderer, VisualElement root, int newVersion)
        {
            if (version == newVersion)
                return;

            version = newVersion;
            Root = root;
            if (koreanFont != null)
                Root.style.unityFontDefinition = FontDefinition.FromSDFFont(koreanFont);

            startButton = Root.Q<Button>("start-match");
            startButton.clicked += StartMatch;
            Root.Q<Button>("reroll-traits").clicked += () =>
            {
                if (match.Phase == TeamDeathmatchPhase.RoundSetup && progression.TryReroll())
                    DrawTraitOffers();
            };
            Root.Q<Button>("arena-restart").clicked += RestartMatch;
            Root.Q<Button>("back-to-heroes").clicked += () => ShowStage(ScreenStage.Heroes);
            for (int i = 0; i < skillMeters.Length; i++)
            {
                var slot = (SkillSlot)i;
                VisualElement card = Root.Q($"arena-skill-{slot}");
                Button upgrade = card.Q<Button>(className: "ability-up");
                upgrade.clicked += () => UpgradeSkill(slot);
                upgradeButtons[i] = upgrade;

                VisualElement meter = card.Q(className: "ability-meter");
                int maxLevel = RoundProgression.GetMaxSkillLevel(slot);
                for (int rank = 0; rank < maxLevel; rank++)
                {
                    var segment = new VisualElement { pickingMode = PickingMode.Ignore };
                    segment.AddToClassList("rank-segment");
                    meter.Add(segment);
                }
                skillMeters[i] = meter;
            }
            arenaCommands = Root.Q(className: "arena-commands");
            arenaMinimap = Root.Q("arena-minimap");
            for (int i = 0; i < minimapMarkers.Length; i++)
            {
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("minimap-dot");
                dot.AddToClassList(TeamDeathmatchArena.TeamAt(i) == Team.Blue ? "dot-blue" : "dot-red");
                dot.EnableInClassList("dot-player", i == 0);
                arenaMinimap.Add(dot);
                minimapMarkers[i] = dot;
            }
            ShowStage(stage);
        }

        private void InitializeMatch()
        {
            progression = new RoundProgression(new System.Random());
            var roster = new Dictionary<int, Team>(TeamDeathmatchArena.ParticipantCount);
            for (int i = 0; i < TeamDeathmatchArena.ParticipantCount; i++)
                roster.Add(i + 1, TeamDeathmatchArena.TeamAt(i));
            match = new TeamDeathmatch(Mathf.Max(1, killsToWinRound), Mathf.Max(1, totalRounds), roster);
            eliminationId = 0;
            selectedHero = -1;
            selectedLine = -1;
            selectedPassives.Clear();
            Array.Fill(selectedSkills, -1);
        }

        private void RestartMatch()
        {
            if (arena != null)
                arena.GetComponent<Camera>().enabled = false;
            if (lobbyCamera != null)
                lobbyCamera.enabled = true;
            InitializeMatch();
            ShowStage(ScreenStage.Heroes);
        }

        private void ShowStage(ScreenStage next)
        {
            stage = next;
            Show("screen", stage != ScreenStage.Arena);
            Show("arena-hud", stage == ScreenStage.Arena);
            Show("hero-select", stage == ScreenStage.Heroes);
            Show("loadout", stage == ScreenStage.Loadout);
            Show("loading", stage == ScreenStage.Loading);
            Show("back-to-heroes", stage == ScreenStage.Loadout && countdown == null);
            Root.Q<ScrollView>("screen").scrollOffset = Vector2.zero;

            switch (stage)
            {
                case ScreenStage.Heroes:
                    DrawHeroes();
                    break;
                case ScreenStage.Loadout:
                    DrawLoadout();
                    break;
                case ScreenStage.Arena:
                    DrawArenaPhase();
                    DrawArenaHud();
                    break;
            }
        }

        private void Show(string name, bool visible)
        {
            Root.Q(name).style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void DrawHeroes()
        {
            VisualElement list = Root.Q("hero-list");
            list.Clear();
            for (int i = 0; i < heroes.Length; i++)
            {
                int index = i;
                ArenaHero hero = heroes[i];
                var card = AddCard(list, $"hero-{i}", hero.Name, $"체력 {hero.Health} · 이동 {hero.Speed:0.0}", () =>
                {
                    selectedHero = index;
                    for (int member = 0; member < lineup.Length; member++)
                        lineup[member] = heroes[(index + member) % heroes.Length];
                    ShowStage(ScreenStage.Loadout);
                }, hero.Role);
                card.style.borderLeftColor = (Color)hero.Accent;
            }
        }

        private void DrawLoadout()
        {
            Root.Q<Label>("loadout-hero").text = heroes[selectedHero].Name;
            DrawRoster("blue-roster", 0);
            DrawRoster("red-roster", TeamDeathmatchArena.TeamSize);
            Root.Q<Label>("countdown-label").text = "";
            Root.Q("loadout-controls").SetEnabled(countdown == null);
            VisualElement linePicker = Root.Q("line-picker");
            linePicker.Clear();
            for (int i = 0; i < lines.Length; i++)
            {
                int index = i;
                var button = AddCard(linePicker, $"line-{i}", lines[i].Name, lines[i].Description, () =>
                {
                    if (selectedLine == index)
                        return;

                    selectedLine = index;
                    selectedPassives.Clear();
                    MarkSelected(linePicker, index);
                    DrawPassives();
                    UpdateStartButton();
                });
                button.EnableInClassList("selected", selectedLine == i);
            }

            DrawPassives();
            VisualElement skillPicker = Root.Q("skill-picker");
            skillPicker.Clear();
            for (int i = 0; i < skillChoices.Length; i++)
            {
                int slot = i;
                var group = new VisualElement();
                group.AddToClassList("slot-group");
                var title = new Label(((SkillSlot)i).ToString());
                title.AddToClassList("slot-title");
                group.Add(title);
                var choices = new VisualElement();
                group.Add(choices);
                skillPicker.Add(group);
                for (int j = 0; j < skillChoices[i].Length; j++)
                {
                    int choice = j;
                    var button = new Button(() =>
                    {
                        selectedSkills[slot] = choice;
                        MarkSelected(choices, choice);
                        UpdateStartButton();
                    })
                    {
                        name = $"skill-{(SkillSlot)i}-{j}",
                        text = skillChoices[i][j]
                    };
                    button.AddToClassList("skill-choice");
                    button.EnableInClassList("selected", selectedSkills[i] == j);
                    choices.Add(button);
                }
            }

            UpdateStartButton();
        }

        private void DrawPassives()
        {
            VisualElement picker = Root.Q("passive-picker");
            picker.Clear();
            if (selectedLine < 0)
            {
                Show("line-intrinsic", false);
                Root.Q<Label>("passive-title").text = "가져갈 특성";
                picker.Add(new Label("특성 라인을 먼저 선택하세요.") { name = "passive-hint" });
                return;
            }

            TraitLine line = lines[selectedLine];
            TraitDefinition intrinsic = line.IntrinsicPassive;
            Root.Q<Label>("line-intrinsic").text = $"{line.Name} 고유 패시브 · {intrinsic.Name} · {intrinsic.Effect} +{intrinsic.BaseValue}%";
            Show("line-intrinsic", true);
            var passives = line.Passives;
            for (int i = 0; i < passives.Count; i++)
            {
                int index = i;
                TraitPassiveOption option = passives[i];
                var button = AddCard(picker, $"passive-{i}", option.Trait.Name,
                    $"{option.Trait.Effect} +{option.Trait.BaseValue}%", () =>
                {
                    if (!selectedPassives.Remove(index))
                        selectedPassives.Add(index);
                    RefreshPassiveBudget();
                }, $"{gradeNames[(int)option.Grade]} · 코스트 {option.Cost}");
                button.AddToClassList(gradeClasses[(int)option.Grade]);
            }
            RefreshPassiveBudget();
        }

        private void RefreshPassiveBudget()
        {
            TraitLine line = lines[selectedLine];
            int spent = 0;
            foreach (int index in selectedPassives)
                spent += line.Passives[index].Cost;
            Root.Q<Label>("passive-title").text = $"가져갈 특성 · {selectedPassives.Count}/{RoundProgression.PassiveLimit}개 · 코스트 {spent}/{line.CostLimit}";
            VisualElement picker = Root.Q("passive-picker");
            for (int i = 0; i < picker.childCount; i++)
            {
                bool selected = selectedPassives.Contains(i);
                picker[i].EnableInClassList("selected", selected);
                picker[i].SetEnabled(selected || (selectedPassives.Count < RoundProgression.PassiveLimit &&
                    spent + line.Passives[i].Cost <= line.CostLimit));
            }
        }

        private void UpdateStartButton()
        {
            startButton.SetEnabled(countdown == null && selectedLine >= 0 &&
                Array.IndexOf(selectedSkills, -1) < 0);
        }

        private void StartMatch()
        {
            if (countdown != null || !startButton.enabledSelf)
                return;

            startButton.SetEnabled(false);
            Root.Q("loadout-controls").SetEnabled(false);
            Show("back-to-heroes", false);
            countdown = StartCoroutine(LoadMatch());
        }

        private IEnumerator LoadMatch()
        {
            for (int remaining = 3; remaining >= 1; remaining--)
            {
                Root.Q<Label>("countdown-label").text = $"전장 입장 · {remaining}";
                yield return new WaitForSecondsRealtime(1f);
            }

            Root.Q<Label>("loading-status").text = "3D 전장 불러오는 중";
            ShowStage(ScreenStage.Loading);
            yield return null;
            if (arena == null && Application.CanStreamedLevelBeLoaded(ArenaScene))
            {
                yield return SceneManager.LoadSceneAsync(ArenaScene, LoadSceneMode.Additive);
                arena = FindAnyObjectByType<TeamDeathmatchArena>();
                if (arena != null)
                {
                    arena.Eliminated += RecordElimination;
                    arena.PointerOverHud = PointerOverHud;
                }
            }

            countdown = null;
            if (arena == null)
            {
                ShowStage(ScreenStage.Loadout);
                Root.Q<Label>("countdown-label").text = "전장을 불러오지 못했습니다.";
                yield break;
            }

            if (lobbyCamera != null)
                lobbyCamera.enabled = false;
            arena.GetComponent<Camera>().enabled = true;
            var skills = new string[skillChoices.Length];
            for (int i = 0; i < skills.Length; i++)
                skills[i] = skillChoices[i][selectedSkills[i]];

            if (progression.TryStart(lines[selectedLine], selectedPassives, skills))
                EnterRound();
        }

        private void EnterRound()
        {
            arena.PrepareRound(progression, selectedSkills, lineup);
            ShowStage(ScreenStage.Arena);
        }

        private void RecordElimination(int attackerId, int victimId)
        {
            if (!match.TryRecordElimination(match.Round, ++eliminationId, attackerId, victimId))
                return;

            if (match.Phase == TeamDeathmatchPhase.Combat)
                DrawArenaHud();
            else
            {
                arena.EndCombat();
                if (match.Phase == TeamDeathmatchPhase.MatchComplete)
                    progression.FinishMatch();
                DrawArenaPhase();
                DrawArenaHud();
                if (match.Phase == TeamDeathmatchPhase.RoundComplete)
                    StartCoroutine(PrepareNextRound());
            }
        }

        private IEnumerator PrepareNextRound()
        {
            yield return new WaitForSecondsRealtime(2f);
            if (match.Phase != TeamDeathmatchPhase.RoundComplete)
                yield break;

            RoundOutcome outcome = match.RoundWinner == Team.Blue ? RoundOutcome.Win : RoundOutcome.Loss;
            if (progression.TryCompleteRound(outcome) && match.TryPrepareNextRound())
                EnterRound();
        }

        private void DrawArenaPhase()
        {
            bool setup = match.Phase == TeamDeathmatchPhase.RoundSetup;
            bool complete = match.Phase == TeamDeathmatchPhase.MatchComplete;
            Show("trait-popup", setup && progression.SelectedOffer == null);
            Show("arena-restart", complete);
            string message = match.Phase switch
            {
                TeamDeathmatchPhase.RoundComplete => $"{TeamName(match.RoundWinner.Value)} 라운드 승리",
                TeamDeathmatchPhase.MatchComplete => match.MatchWinner.HasValue
                    ? $"{TeamName(match.MatchWinner.Value)} 경기 승리" : "경기 무승부",
                _ => ""
            };
            Root.Q<Label>("arena-result").text = message;
            Show("arena-announcement", message.Length > 0);
            if (setup && progression.SelectedOffer == null)
                DrawTraitOffers();
        }

        private void DrawTraitOffers()
        {
            string bonus = progression.PreviousOutcome switch
            {
                RoundOutcome.Win => "직전 라운드 승리 · 후보 1개 추가",
                RoundOutcome.Loss => "직전 라운드 패배 · 고등급 등장 확률 증가",
                _ => "Q·W·E 해금"
            };
            if (progression.Round == RoundProgression.UltimateUnlockRound)
                bonus = "R 해금 · " + bonus;
            Root.Q<Label>("round-bonus").text = bonus;
            TraitGradeChances chances = progression.Chances;
            Root.Q<Label>("grade-chances").text = $"일반 {chances.Common:0.#}% · 희귀 {chances.Rare}% · 영웅 {chances.Epic}% · 전설 {chances.Legendary}% · 신화 {chances.Mythic:0.#}%";
            Root.Q<Label>("trait-title").text = $"특성 선택 · {progression.Offers.Count}개 중 1개";
            var reroll = Root.Q<Button>("reroll-traits");
            reroll.text = $"리롤 · {progression.RerollCount}장";
            reroll.SetEnabled(progression.RerollCount > 0);

            VisualElement offers = Root.Q("trait-offers");
            offers.Clear();
            for (int i = 0; i < progression.Offers.Count; i++)
            {
                TraitOffer offer = progression.Offers[i];
                TraitOffer preview = progression.PreviewTrait(offer);
                int resultGrade = (int)preview.Grade;
                string grade = offer.Grade == preview.Grade ? gradeNames[resultGrade]
                    : $"{gradeNames[(int)offer.Grade]} → {gradeNames[resultGrade]} 합성";
                var button = AddCard(offers, $"trait-{i}", offer.Trait.Name,
                    $"{preview.Trait.Effect} +{preview.Value}%", () =>
                    {
                        if (match.Phase != TeamDeathmatchPhase.RoundSetup || !progression.TryChooseTrait(offer))
                            return;
                        TryStartCombat();
                        DrawArenaPhase();
                        DrawArenaHud();
                    }, grade);
                button.AddToClassList(gradeClasses[resultGrade]);
            }
        }

        private void ReadUpgradeInput()
        {
            var keys = Keyboard.current;
            if (keys == null || (!keys.leftCtrlKey.isPressed && !keys.rightCtrlKey.isPressed))
                return;

            if (keys.qKey.wasPressedThisFrame)
                UpgradeSkill(SkillSlot.Q);
            if (keys.wKey.wasPressedThisFrame)
                UpgradeSkill(SkillSlot.W);
            if (keys.eKey.wasPressedThisFrame)
                UpgradeSkill(SkillSlot.E);
            if (keys.rKey.wasPressedThisFrame)
                UpgradeSkill(SkillSlot.R);
        }

        private void UpgradeSkill(SkillSlot slot)
        {
            if (stage == ScreenStage.Arena && (match.Phase == TeamDeathmatchPhase.RoundSetup ||
                match.Phase == TeamDeathmatchPhase.Combat) && progression.TryUpgradeSkill(slot))
            {
                if (TryStartCombat())
                    DrawArenaPhase();
                DrawArenaHud();
            }
        }

        private bool TryStartCombat()
        {
            if (!progression.CanCompleteRound || !match.TryStartRound())
                return false;

            arena.BeginCombat();
            return true;
        }

        private bool PointerOverHud(Vector2 screenPosition)
        {
            if (Root?.panel == null)
                return false;

            Vector2 topLeft = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(Root.panel, topLeft);
            return arenaCommands.worldBound.Contains(panelPoint) || arenaMinimap.worldBound.Contains(panelPoint);
        }

        private string ScoreText(Team team)
        {
            return $"{TeamName(team)} · 처치 {match.GetRoundKills(team)} · 라운드 승리 {match.GetRoundsWon(team)}";
        }

        private static string TeamName(Team team) => team == Team.Blue ? "파랑 팀" : "빨강 팀";

        private static TraitPassiveOption Passive(string name, string effect, int value, TraitStat stat, TraitGrade grade)
        {
            return new TraitPassiveOption(new TraitDefinition(name, effect, value, stat), grade);
        }

        private void DrawRoster(string name, int first)
        {
            var text = new System.Text.StringBuilder();
            for (int i = first; i < first + TeamDeathmatchArena.TeamSize; i++)
            {
                if (i > first)
                    text.AppendLine();
                text.Append(lineup[i].Name).Append(i == 0 ? " · 나" : " · 봇");
            }
            Root.Q<Label>(name).text = text.ToString();
        }

        private void DrawArenaHud()
        {
            Root.Q<Label>("arena-round").text = $"{match.Round}/{match.TotalRounds} 라운드 · 목표 {match.KillsToWinRound} 처치";
            Root.Q<Label>("arena-blue").text = ScoreText(Team.Blue);
            Root.Q<Label>("arena-red").text = ScoreText(Team.Red);
            Root.Q<Label>("arena-hero").text = arena.PlayerAlive
                ? $"{heroes[selectedHero].Name} · 체력 {arena.PlayerHealth}/{arena.PlayerMaxHealth}"
                : $"{heroes[selectedHero].Name} · 관전";
            ProgressBar health = Root.Q<ProgressBar>("arena-health");
            health.highValue = arena.PlayerMaxHealth;
            health.value = arena.PlayerHealth;
            bool upgrading = match.Phase == TeamDeathmatchPhase.RoundSetup || match.Phase == TeamDeathmatchPhase.Combat;
            VisualElement budget = Root.Q("upgrade-budget");
            budget.style.display = upgrading && progression.UpgradeLimit > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            int remaining = progression.UpgradeLimit - progression.UpgradeCount;
            for (int i = 0; i < budget.childCount; i++)
            {
                budget[i].style.display = i < progression.UpgradeLimit ? DisplayStyle.Flex : DisplayStyle.None;
                budget[i].EnableInClassList("budget-filled", i < remaining);
            }

            TraitOffer gained = progression.GrantedTrait;
            Show("active-trait", gained != null);
            if (gained != null)
                Root.Q<Label>("active-trait").text = $"{gained.Trait.Name} · {gradeNames[(int)gained.Grade]}" +
                    (gained.Grade != progression.SelectedOffer.Grade ? " 합성" : "");

            for (int i = 0; i < progression.Skills.Count; i++)
            {
                var slot = (SkillSlot)i;
                int level = progression.GetSkillLevel(slot);
                float cooldown = arena.GetCooldown(slot);
                var card = Root.Q($"arena-skill-{slot}");
                bool canUpgrade = upgrading && progression.CanUpgrade(slot);
                card.EnableInClassList("ability-locked", level == 0 && !canUpgrade);
                card.EnableInClassList("ability-cooldown", cooldown > 0f);
                card.EnableInClassList("ability-ready-upgrade", canUpgrade);
                card.EnableInClassList("ability-aiming", arena.PendingSkill == slot);
                upgradeButtons[i].style.display = canUpgrade ? DisplayStyle.Flex : DisplayStyle.None;
                card.Q<Label>(className: "ability-name").text = progression.Skills[i];
                card.Q<Label>(className: "ability-status").text = cooldown > 0f ? $"{cooldown:0.0}" : "";
                VisualElement meter = skillMeters[i];
                for (int rank = 0; rank < meter.childCount; rank++)
                    meter[rank].EnableInClassList("rank-filled", rank < level);
            }

            for (int i = 0; i < minimapMarkers.Length; i++)
            {
                bool alive = arena.TryGetMarker(i, out Vector2 position);
                VisualElement dot = minimapMarkers[i];
                dot.style.display = alive ? DisplayStyle.Flex : DisplayStyle.None;
                dot.style.left = Length.Percent(position.x * 100f);
                dot.style.top = Length.Percent(position.y * 100f);
            }
        }

        private static void MarkSelected(VisualElement parent, int selectedIndex)
        {
            for (int i = 0; i < parent.childCount; i++)
                parent[i].EnableInClassList("selected", i == selectedIndex);
        }

        private static Button AddCard(VisualElement parent, string name, string title, string detail, Action click,
            string tag = null)
        {
            var button = new Button(click) { name = name, tooltip = title };
            button.AddToClassList("card");
            if (tag != null)
                AddCardLabel(button, tag, "card-tag");
            AddCardLabel(button, title, "card-title");
            AddCardLabel(button, detail, "card-detail");
            parent.Add(button);
            return button;
        }

        private static void AddCardLabel(Button button, string text, string style)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            button.Add(label);
        }
    }
}
