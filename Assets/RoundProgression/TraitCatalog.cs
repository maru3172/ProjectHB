namespace ProjectHB.RoundProgression
{
    internal sealed class TraitCatalog
    {
        private readonly TraitDefinition[] burstCounters =
        {
            new TraitDefinition("반격 방벽", "라운드 첫 피격 직전 최대 체력 비례 보호막", 9, TraitStat.OpeningShield),
            new TraitDefinition("피해 분산", "받는 피해 감소", 4, TraitStat.DamageReduction),
            new TraitDefinition("응급 수액", "F · 자신의 최대 체력 비례 회복", 17, TraitStat.RecoveryDose, use: TraitUse.Consumable)
        };

        private readonly TraitDefinition[] pursuitCounters =
        {
            new TraitDefinition("이탈 신호", "F · 둔화를 해제하고 잠시 이동 속도 증가", 13, TraitStat.ActiveSprint, TraitUse.Active),
            new TraitDefinition("호위막", "W 사용 시 가까운 아군 한 명에게 보호막", 11, TraitStat.SharedWard),
            new TraitDefinition("역추격", "기본 공격 적중 시 1초 둔화", 12, TraitStat.PursuitSlow)
        };

        private readonly TraitDefinition[] guardCounters =
        {
            new TraitDefinition("압박 속행", "스킬 적중 후 2초 안에 다음 기본 공격 피해 증가", 11, TraitStat.FollowUpDamage),
            new TraitDefinition("틈새 기동", "스킬 적중 후 거리를 벌리면 Q와 E 쿨타임 감소", 12, TraitStat.Reentry),
            new TraitDefinition("긴급 호위", "F · 자신과 가까운 아군 한 명에게 보호막 및 둔화 해제", 12, TraitStat.ActiveWard, TraitUse.Active)
        };

        private readonly TraitDefinition[] recoveryCounters =
        {
            new TraitDefinition("회복 방해", "공격 적중 후 3초 동안 대상의 받는 회복량 감소", 15, TraitStat.HealingReduction),
            new TraitDefinition("격파 압박", "스킬 적중 후 2초 안에 다음 기본 공격 피해 증가", 13, TraitStat.FollowUpDamage),
            new TraitDefinition("재정비 수액", "F · 자신의 최대 체력 비례 회복", 19, TraitStat.RecoveryDose, use: TraitUse.Consumable)
        };

        private readonly TraitDefinition[] neutralCounters;

        public TraitCatalog()
        {
            neutralCounters = new[] { burstCounters[1], pursuitCounters[0], recoveryCounters[0] };
            var opening = new TraitDefinition("급습", "적마다 첫 공격의 피해 증가", 7, TraitStat.FirstHitDamage);
            var followUp = new TraitDefinition("연속 타격", "스킬 적중 후 2초 안에 다음 기본 공격 피해 증가", 11, TraitStat.FollowUpDamage);
            var reentry = new TraitDefinition("재진입", "스킬 적중 후 거리를 벌리면 Q와 E 쿨타임 감소", 14, TraitStat.Reentry);
            var pressure = new TraitDefinition("추격자", "이동 속도 증가", 5, TraitStat.MoveSpeed);
            var mark = new TraitDefinition("제압 타격", "기본 공격 적중 시 1초 둔화", 13, TraitStat.PursuitSlow);
            var sprint = new TraitDefinition("질풍", "F · 둔화를 해제하고 잠시 이동 속도 증가", 16, TraitStat.ActiveSprint, TraitUse.Active);
            var guard = new TraitDefinition("전열 방벽", "라운드 첫 피격 직전 최대 체력 비례 보호막", 10, TraitStat.OpeningShield);
            var shared = new TraitDefinition("방벽 공유", "W 사용 시 가까운 아군 한 명에게 보호막", 15, TraitStat.SharedWard);
            var ward = new TraitDefinition("전열 구조", "F · 자신과 가까운 아군 한 명에게 보호막 및 둔화 해제", 16, TraitStat.ActiveWard, TraitUse.Active);
            var recovery = new TraitDefinition("재생 본능", "라운드 한 번, 체력 35% 이하로 떨어지면 회복", 11, TraitStat.LowHealthRecovery);
            var sustain = new TraitDefinition("지속 재생", "받는 회복량 증가", 10, TraitStat.HealingReceived);
            var aid = new TraitDefinition("야전 호위", "W 사용 시 가까운 아군 한 명에게 보호막", 14, TraitStat.SharedWard);

            Lines = new[]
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
                        new TraitDefinition("예리한 일격", "스킬 피해 증가", 4, TraitStat.SkillDamage),
                        new TraitDefinition("틈새 포착", "치명타 확률 증가", 3, TraitStat.CriticalChance),
                        new TraitDefinition("빠른 추격", "이동 속도 증가", 3, TraitStat.MoveSpeed),
                        new TraitDefinition("전투 집중", "스킬 재사용 대기시간 감소", 3, TraitStat.CooldownReduction),
                        burstCounters[2], recoveryCounters[0]
                    },
                    new TraitRoute("기습", "첫 타격 이후 화력을 몰거나 다시 진입합니다.",
                        new TraitRouteNode(opening), new TraitRouteNode(followUp, opening, 2), new TraitRouteNode(reentry, opening, 2),
                        new TraitRouteNode(new TraitDefinition("승부타", "스킬 적중 뒤 다음 기본 공격 피해 증가", 20, TraitStat.FollowUpDamage), followUp, 6),
                        new TraitRouteNode(new TraitDefinition("연쇄 진입", "스킬 적중 후 거리를 벌리면 Q와 E 쿨타임 감소", 22, TraitStat.Reentry), reentry, 6)),
                    new TraitRoute("추격", "대상을 놓치지 않고 이동기를 운영합니다.",
                        new TraitRouteNode(pressure), new TraitRouteNode(mark, pressure, 2), new TraitRouteNode(sprint, pressure, 2),
                        new TraitRouteNode(new TraitDefinition("봉쇄", "기본 공격 적중 시 1초 둔화", 21, TraitStat.PursuitSlow), mark, 6),
                        new TraitRouteNode(new TraitDefinition("쾌속 돌입", "F · 둔화를 해제하고 잠시 이동 속도 증가", 25, TraitStat.ActiveSprint, TraitUse.Active), sprint, 6))),
                new TraitLine("생존", "피해를 견디고 전투를 이어갑니다.", 5,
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
                        new TraitDefinition("강철 의지", "최대 체력 증가", 5, TraitStat.MaxHealth),
                        new TraitDefinition("충격 흡수", "받는 피해 감소", 3, TraitStat.DamageReduction),
                        new TraitDefinition("응급 처치", "받는 회복량 증가", 5, TraitStat.HealingReceived),
                        new TraitDefinition("방벽 강화", "보호막 흡수량 증가", 6, TraitStat.ShieldStrength),
                        recoveryCounters[2], pursuitCounters[0]
                    },
                    new TraitRoute("방벽", "첫 충돌을 맡거나 아군을 보호합니다.",
                        new TraitRouteNode(guard), new TraitRouteNode(shared, guard, 2), new TraitRouteNode(ward, guard, 2),
                        new TraitRouteNode(new TraitDefinition("전우 보호", "W 사용 시 가까운 아군 한 명에게 보호막", 24, TraitStat.SharedWard), shared, 6),
                        new TraitRouteNode(new TraitDefinition("수호 진형", "F · 자신과 가까운 아군 한 명에게 보호막 및 둔화 해제", 24, TraitStat.ActiveWard, TraitUse.Active), ward, 6)),
                    new TraitRoute("회복", "낮은 체력을 회복해 재교전을 준비합니다.",
                        new TraitRouteNode(recovery), new TraitRouteNode(sustain, recovery, 2), new TraitRouteNode(aid, recovery, 2),
                        new TraitRouteNode(new TraitDefinition("불사 의지", "라운드 한 번, 체력 35% 이하로 떨어지면 회복", 20, TraitStat.LowHealthRecovery), sustain, 6),
                        new TraitRouteNode(new TraitDefinition("공동 방호", "W 사용 시 가까운 아군 한 명에게 보호막", 22, TraitStat.SharedWard), aid, 6)))
            };
        }

        public TraitLine[] Lines { get; }

        public TraitDefinition[] Counters(TraitFocus focus)
        {
            return focus switch
            {
                TraitFocus.Pursuit => pursuitCounters,
                TraitFocus.Guard => guardCounters,
                TraitFocus.Recovery => recoveryCounters,
                TraitFocus.Burst => burstCounters,
                _ => neutralCounters
            };
        }

        private static TraitPassiveOption Passive(string name, string effect, int value, TraitStat stat, TraitGrade grade)
        {
            return new TraitPassiveOption(new TraitDefinition(name, effect, value, stat), grade);
        }
    }
}
