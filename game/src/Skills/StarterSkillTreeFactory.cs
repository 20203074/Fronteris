#nullable enable
using System.Collections.Generic;

namespace Fronteris.Skills;

public static class StarterSkillTreeFactory
{
    public const string CoreOathId = "core_oath";
    public const string AtkWhirlwindId = "atk_whirlwind";
    public const string AtkBladeId = "atk_blade";
    public const string AtkWideId = "atk_wide";
    public const string AtkEvoCrimsonId = "atk_evo_crimson";
    public const string AtkEvoCrescentId = "atk_evo_crescent";
    public const string MobDashId = "mob_dash";
    public const string MobHasteId = "mob_haste";
    public const string MobMultiProjId = "mob_multi_proj";
    public const string DefAegisId = "def_aegis";
    public const string DefFortitudeId = "def_fortitude";
    public const string DefThornsId = "def_thorns";
    public const string BridgeCycloneDashId = "bridge_cyclone_dash";
    public const string BridgeCounterSlashId = "bridge_counter_slash";

    public const int DefaultInitialSp = 15;

    public static SkillTreeData CreateStarterTree()
    {
        var nodes = new List<SkillNodeData>
        {
            // 1. Core (Center r=0)
            new SkillNodeData
            {
                Id = CoreOathId,
                DisplayName = "프론테리스의 서약",
                Description = "경계의 여정을 시작하는 핵심 서약입니다. 모든 계열 스킬의 근간이 됩니다.",
                Branch = SkillBranch.Core,
                Kind = SkillNodeKind.Core,
                Slot = SkillSlot.None,
                AngleDeg = 0.0f,
                RadiusNorm = 0.0f,
                MaxLevel = 1,
                SpCostPerLevel = 0,
                ModifierSummaryPerLevel = new[]
                {
                    "공격 · 기동 · 방어 3계열 경로 해금",
                },
            },

            // 2. Attack Active Q (Top sector centered around -90 deg)
            new SkillNodeData
            {
                Id = AtkWhirlwindId,
                DisplayName = "회전베기",
                Description = "검을 360도 휘둘러 주위 적을 3회 연속 베어냅니다. (단축키 Q)",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Active,
                Slot = SkillSlot.ActiveQ,
                AngleDeg = -90.0f,
                RadiusNorm = 0.37f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [CoreOathId] = 1 },
                BaseTags = SkillTag.Attack | SkillTag.Melee | SkillTag.AoE,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: 기본 피해 100% × 3타, 반경 1.8m, 쿨타임 4.0초",
                    "Lv.2: 기본 피해 120% × 3타, 반경 1.8m, 쿨타임 4.0초",
                    "Lv.3: 기본 피해 140% × 3타, 반경 1.8m (진화 노드 해금)",
                },
            },

            // 3. Attack Passive: Blade
            new SkillNodeData
            {
                Id = AtkBladeId,
                DisplayName = "예리한 칼날",
                Description = "모든 [공격] 태그 스킬의 최종 피해량을 증폭합니다.",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = -118.0f,
                RadiusNorm = 0.62f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [AtkWhirlwindId] = 1 },
                BaseTags = SkillTag.Attack,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: [공격] 스킬 피해 +15%",
                    "Lv.2: [공격] 스킬 피해 +30%",
                    "Lv.3: [공격] 스킬 피해 +45%",
                },
            },

            // 4. Attack Passive: Wide
            new SkillNodeData
            {
                Id = AtkWideId,
                DisplayName = "광역 검기",
                Description = "모든 [광역] 태그 스킬의 유효 반경을 확장합니다.",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = -62.0f,
                RadiusNorm = 0.62f,
                MaxLevel = 2,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [AtkWhirlwindId] = 1 },
                BaseTags = SkillTag.AoE,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: [광역] 스킬 반경 +20%",
                    "Lv.2: [광역] 스킬 반경 +40%",
                },
            },

            // 5. Attack Evolution A: Crimson Vortex (Mutually exclusive with Crescent)
            new SkillNodeData
            {
                Id = AtkEvoCrimsonId,
                DisplayName = "진화 A: 핏빛 회오리",
                Description = "회전베기를 붉은 화염 회오리로 진화시킵니다. [화염] 태그를 부여하고 타격 수를 5회로 늘리며 반경 증가 및 타격당 체력을 회복합니다.",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Evolution,
                Slot = SkillSlot.None,
                AngleDeg = -108.0f,
                RadiusNorm = 0.92f,
                MaxLevel = 1,
                SpCostPerLevel = 2,
                RequiredAll = new Dictionary<string, int> { [AtkWhirlwindId] = 3 },
                ExclusiveGroupId = "evo_whirlwind",
                GrantedTags = SkillTag.Flame,
                TargetSkillId = AtkWhirlwindId,
                ModifierSummaryPerLevel = new[]
                {
                    "회전베기 → [화염] 주입, 타격 3→5회, 반경 +25%, 타격당 HP 회복 (일식 참격파와 배타)",
                },
            },

            // 6. Attack Evolution B: Crescent Wave (Mutually exclusive with Crimson)
            new SkillNodeData
            {
                Id = AtkEvoCrescentId,
                DisplayName = "진화 B: 일식 참격파",
                Description = "회전베기를 전방 관통 보라·금빛 초승달 검기 투사체로 진화시킵니다. [투사체] 태그가 주입되어 분산 사격술과 연동됩니다.",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Evolution,
                Slot = SkillSlot.None,
                AngleDeg = -72.0f,
                RadiusNorm = 0.92f,
                MaxLevel = 1,
                SpCostPerLevel = 2,
                RequiredAll = new Dictionary<string, int> { [AtkWhirlwindId] = 3 },
                ExclusiveGroupId = "evo_whirlwind",
                GrantedTags = SkillTag.Projectile,
                TargetSkillId = AtkWhirlwindId,
                ModifierSummaryPerLevel = new[]
                {
                    "회전베기 → [투사체] 주입, 전방 관통 검기 단발 260% 배율 (핏빛 회오리와 배타)",
                },
            },

            // 7. Mobility Active E (Bottom-Right sector centered around +30 deg)
            new SkillNodeData
            {
                Id = MobDashId,
                DisplayName = "질풍 돌진",
                Description = "바람을 가르며 전방으로 빠르게 돌진하고 3장의 잔상을 남깁니다. (단축키 E)",
                Branch = SkillBranch.Mobility,
                Kind = SkillNodeKind.Active,
                Slot = SkillSlot.ActiveE,
                AngleDeg = 30.0f,
                RadiusNorm = 0.37f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [CoreOathId] = 1 },
                BaseTags = SkillTag.Mobility | SkillTag.Dash,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: 돌진 거리 3.2m, 잔상 3장, 쿨타임 3.0초",
                    "Lv.2: 돌진 거리 3.7m, 잔상 3장 (폭풍 질주 융합 해금)",
                    "Lv.3: 돌진 거리 4.2m, 잔상 3장, 쿨타임 3.0초",
                },
            },

            // 8. Mobility Passive: Haste
            new SkillNodeData
            {
                Id = MobHasteId,
                DisplayName = "신속의 율동",
                Description = "모든 [기동] 태그 스킬의 재사용 대기시간을 단축합니다. 융합으로 [기동]을 얻은 스킬에도 적용됩니다.",
                Branch = SkillBranch.Mobility,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = 20.0f,
                RadiusNorm = 0.64f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [MobDashId] = 1 },
                BaseTags = SkillTag.Mobility,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: 모든 [기동] 스킬 쿨타임 -12%",
                    "Lv.2: 모든 [기동] 스킬 쿨타임 -24%",
                    "Lv.3: 모든 [기동] 스킬 쿨타임 -36%",
                },
            },

            // 9. Mobility Passive: Multi Projectile
            new SkillNodeData
            {
                Id = MobMultiProjId,
                DisplayName = "분산 사격술",
                Description = "모든 [투사체] 태그 스킬의 투사체 수를 증가시켜 부채꼴로 다중 발사합니다.",
                Branch = SkillBranch.Mobility,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = 38.0f,
                RadiusNorm = 0.92f,
                MaxLevel = 2,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [MobHasteId] = 1 },
                BaseTags = SkillTag.Projectile,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: 모든 [투사체] 스킬 투사체 수 +1",
                    "Lv.2: 모든 [투사체] 스킬 투사체 수 +2 (최대 3갈래)",
                },
            },

            // 10. Defense Active R (Bottom-Left sector centered around +150 deg)
            new SkillNodeData
            {
                Id = DefAegisId,
                DisplayName = "성광 가드",
                Description = "황금 성광 방벽을 전개해 주위 적에게 피해와 경직을 입힙니다. (단축키 R)",
                Branch = SkillBranch.Defense,
                Kind = SkillNodeKind.Active,
                Slot = SkillSlot.ActiveR,
                AngleDeg = 150.0f,
                RadiusNorm = 0.37f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [CoreOathId] = 1 },
                BaseTags = SkillTag.Defense | SkillTag.AoE,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: 방벽 1.5초, 반경 2.0m, 주변 피해 70% + 경직, 쿨타임 5.0초",
                    "Lv.2: 방벽 1.5초, 반경 2.0m, 주변 피해 85% (심판의 반격 융합 해금)",
                    "Lv.3: 방벽 1.5초, 반경 2.0m, 주변 피해 100% + 경직, 쿨타임 5.0초",
                },
            },

            // 11. Defense Passive: Fortitude
            new SkillNodeData
            {
                Id = DefFortitudeId,
                DisplayName = "견고한 신념",
                Description = "모든 [방어] 태그 스킬의 방벽 지속시간과 유효 반경을 증가시킵니다.",
                Branch = SkillBranch.Defense,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = 172.0f,
                RadiusNorm = 0.64f,
                MaxLevel = 3,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [DefAegisId] = 1 },
                BaseTags = SkillTag.Defense,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: [방어] 지속 +25%, 반경 +15%",
                    "Lv.2: [방어] 지속 +50%, 반경 +30%",
                    "Lv.3: [방어] 지속 +75%, 반경 +45%",
                },
            },

            // 12. Defense Passive: Thorns
            new SkillNodeData
            {
                Id = DefThornsId,
                DisplayName = "성광 잔향",
                Description = "[방어] 스킬 발동 시 추가 [광역] 성광 폭발을 일으키고 [성광] 태그를 부여합니다.",
                Branch = SkillBranch.Defense,
                Kind = SkillNodeKind.Passive,
                Slot = SkillSlot.None,
                AngleDeg = 128.0f,
                RadiusNorm = 0.64f,
                MaxLevel = 2,
                SpCostPerLevel = 1,
                RequiredAll = new Dictionary<string, int> { [DefAegisId] = 1 },
                BaseTags = SkillTag.Defense | SkillTag.AoE,
                GrantedTags = SkillTag.Holy,
                TargetSkillId = DefAegisId,
                ModifierSummaryPerLevel = new[]
                {
                    "Lv.1: [방어] 발동 시 추가 [광역] 성광 폭발 (+80%)",
                    "Lv.2: [방어] 발동 시 추가 [광역] 성광 폭발 (+160%)",
                },
            },

            // 13. Bridge: Attack <-> Mobility (-30 deg midpoint)
            new SkillNodeData
            {
                Id = BridgeCycloneDashId,
                DisplayName = "융합: 폭풍 질주",
                Description = "회전베기(Lv.2) 또는 질풍 돌진(Lv.2)으로 해금됩니다. 회전베기에 [기동] 태그를 주입하고 시전 시 전방으로 2.6m 돌진하며 발동합니다.",
                Branch = SkillBranch.Attack,
                Kind = SkillNodeKind.Bridge,
                Slot = SkillSlot.None,
                AngleDeg = -30.0f,
                RadiusNorm = 0.62f,
                MaxLevel = 1,
                SpCostPerLevel = 2,
                RequiredAny = new Dictionary<string, int>
                {
                    [AtkWhirlwindId] = 2,
                    [MobDashId] = 2,
                },
                GrantedTags = SkillTag.Mobility,
                TargetSkillId = AtkWhirlwindId,
                ModifierSummaryPerLevel = new[]
                {
                    "회전베기 → [기동] 태그 주입 + 전방 2.6m 돌진 연계 (신속의 율동 쿨감 적용)",
                },
            },

            // 14. Bridge: Attack <-> Defense (-150 deg midpoint)
            new SkillNodeData
            {
                Id = BridgeCounterSlashId,
                DisplayName = "융합: 심판의 반격",
                Description = "회전베기(Lv.2) 또는 성광 가드(Lv.2)로 해금됩니다. 성광 가드 시전 직후 [방어] 태그가 붙은 강화 회전베기를 쿨타임 없이 자동 연계 발동합니다.",
                Branch = SkillBranch.Defense,
                Kind = SkillNodeKind.Bridge,
                Slot = SkillSlot.None,
                AngleDeg = -150.0f,
                RadiusNorm = 0.62f,
                MaxLevel = 1,
                SpCostPerLevel = 2,
                RequiredAny = new Dictionary<string, int>
                {
                    [AtkWhirlwindId] = 2,
                    [DefAegisId] = 2,
                },
                GrantedTags = SkillTag.Defense,
                TargetSkillId = DefAegisId,
                ModifierSummaryPerLevel = new[]
                {
                    "성광 가드 직후 [방어] 강화 회전베기 무쿨타임 자동 연계",
                },
            },
        };

        return new SkillTreeData("fronteris_starter", CoreOathId, DefaultInitialSp, nodes);
    }
}
