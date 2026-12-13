using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectHB.RoundProgression
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class TraitIcon : VisualElement
    {
        private const float DrawingSize = 24f;
        private static readonly Color StrokeColor = new Color32(224, 238, 244, 255);

        private static readonly Dictionary<TraitStat, (float X, float Y)[][]> Strokes =
            new Dictionary<TraitStat, (float X, float Y)[][]>
            {
                [TraitStat.SkillDamage] = new[]
                {
                    new[] { (13f, 2f), (5f, 13f), (11f, 13f), (9f, 22f), (19f, 10f), (13f, 10f), (13f, 2f) }
                },
                [TraitStat.CriticalChance] = new[]
                {
                    new[] { (12f, 2f), (14.5f, 9f), (22f, 12f), (14.5f, 15f), (12f, 22f), (9.5f, 15f), (2f, 12f), (9.5f, 9f), (12f, 2f) }
                },
                [TraitStat.MoveSpeed] = new[]
                {
                    new[] { (4f, 6f), (10f, 12f), (4f, 18f) },
                    new[] { (11f, 6f), (17f, 12f), (11f, 18f) }
                },
                [TraitStat.CooldownReduction] = new[]
                {
                    new[] { (6f, 4f), (18f, 4f) },
                    new[] { (6f, 20f), (18f, 20f) },
                    new[] { (7f, 4f), (7f, 7f), (12f, 12f), (17f, 17f), (17f, 20f) },
                    new[] { (17f, 4f), (17f, 7f), (12f, 12f), (7f, 17f), (7f, 20f) }
                },
                [TraitStat.MaxHealth] = new[]
                {
                    new[] { (12f, 20f), (4f, 12f), (3f, 8f), (5f, 5f), (8f, 4f), (12f, 7f), (16f, 4f), (19f, 5f), (21f, 8f), (20f, 12f), (12f, 20f) }
                },
                [TraitStat.DamageReduction] = new[]
                {
                    new[] { (4f, 7f), (12f, 3f), (20f, 7f), (19f, 15f), (12f, 21f), (5f, 15f), (4f, 7f) },
                    new[] { (8f, 12f), (16f, 12f) }
                },
                [TraitStat.HealingReceived] = new[]
                {
                    new[] { (9f, 4f), (15f, 4f), (15f, 9f), (20f, 9f), (20f, 15f), (15f, 15f), (15f, 20f), (9f, 20f), (9f, 15f), (4f, 15f), (4f, 9f), (9f, 9f), (9f, 4f) }
                },
                [TraitStat.ShieldStrength] = new[]
                {
                    new[] { (4f, 7f), (12f, 3f), (20f, 7f), (19f, 15f), (12f, 21f), (5f, 15f), (4f, 7f) },
                    new[] { (8f, 13f), (11f, 16f), (16f, 10f) }
                },
                [TraitStat.FirstHitDamage] = new[]
                {
                    new[] { (7f, 15f), (16f, 6f), (21f, 3f), (18f, 8f), (9f, 17f) },
                    new[] { (5f, 14f), (10f, 19f) },
                    new[] { (7f, 17f), (3f, 21f) }
                },
                [TraitStat.FollowUpDamage] = new[]
                {
                    new[] { (3f, 17f), (12f, 8f), (11f, 13f) },
                    new[] { (9f, 21f), (20f, 9f), (19f, 15f) },
                    new[] { (16f, 5f), (20f, 5f), (20f, 9f) }
                },
                [TraitStat.Reentry] = new[]
                {
                    new[] { (18f, 7f), (7f, 7f), (4f, 10f), (4f, 16f), (17f, 16f) },
                    new[] { (13f, 12f), (17f, 16f), (13f, 20f) },
                    new[] { (14f, 3f), (18f, 7f), (14f, 11f) }
                },
                [TraitStat.OpeningShield] = new[]
                {
                    new[] { (4f, 7f), (12f, 3f), (20f, 7f), (19f, 15f), (12f, 21f), (5f, 15f), (4f, 7f) },
                    new[] { (13f, 7f), (9f, 12f), (13f, 12f), (11f, 17f) }
                },
                [TraitStat.SharedWard] = new[]
                {
                    new[] { (3f, 6f), (9f, 3f), (15f, 6f), (15f, 11f), (9f, 16f), (4f, 12f), (3f, 6f) },
                    new[] { (12f, 9f), (16f, 7f), (21f, 10f), (20f, 16f), (16f, 20f), (12f, 17f) }
                },
                [TraitStat.LowHealthRecovery] = new[]
                {
                    new[] { (2f, 12f), (7f, 12f), (10f, 6f), (13f, 18f), (16f, 12f), (22f, 12f) }
                },
                [TraitStat.PursuitSlow] = new[]
                {
                    new[] { (12f, 3f), (12f, 21f) },
                    new[] { (4f, 7f), (20f, 17f) },
                    new[] { (4f, 17f), (20f, 7f) },
                    new[] { (9f, 5f), (12f, 8f), (15f, 5f) },
                    new[] { (9f, 19f), (12f, 16f), (15f, 19f) }
                },
                [TraitStat.HealingReduction] = new[]
                {
                    new[] { (9f, 5f), (15f, 5f), (15f, 9f), (19f, 9f), (19f, 15f), (15f, 15f), (15f, 19f), (9f, 19f), (9f, 15f), (5f, 15f), (5f, 9f), (9f, 9f), (9f, 5f) },
                    new[] { (4f, 20f), (20f, 4f) }
                },
                [TraitStat.ActiveWard] = new[]
                {
                    new[] { (4f, 7f), (12f, 3f), (20f, 7f), (19f, 15f), (12f, 21f), (5f, 15f), (4f, 7f) },
                    new[] { (12f, 8f), (12f, 15f) },
                    new[] { (8.5f, 11.5f), (15.5f, 11.5f) }
                },
                [TraitStat.ActiveSprint] = new[]
                {
                    new[] { (8f, 4f), (14f, 4f), (14f, 12f), (20f, 15f), (21f, 19f), (7f, 19f), (5f, 16f), (8f, 4f) },
                    new[] { (3f, 10f), (6f, 10f) },
                    new[] { (2f, 14f), (5f, 14f) }
                },
                [TraitStat.RecoveryDose] = new[]
                {
                    new[] { (9f, 4f), (15f, 4f), (15f, 8f), (19f, 13f), (19f, 19f), (16f, 21f), (8f, 21f), (5f, 19f), (5f, 13f), (9f, 8f), (9f, 4f) },
                    new[] { (8f, 14f), (16f, 14f) },
                    new[] { (12f, 11f), (12f, 17f) }
                },
            };

        private readonly TraitStat stat;

        public TraitIcon(TraitStat stat)
        {
            this.stat = stat;
            AddToClassList("trait-icon");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            float scale = Mathf.Min(rect.width, rect.height) / DrawingSize;
            if (scale <= 0f || !Strokes.TryGetValue(stat, out var strokes))
                return;

            Vector2 origin = rect.center - Vector2.one * (DrawingSize * scale * .5f);
            Painter2D painter = context.painter2D;
            painter.lineWidth = 1.75f * scale;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.strokeColor = StrokeColor;
            foreach (var stroke in strokes)
            {
                painter.BeginPath();
                painter.MoveTo(origin + new Vector2(stroke[0].X, stroke[0].Y) * scale);
                for (int index = 1; index < stroke.Length; index++)
                    painter.LineTo(origin + new Vector2(stroke[index].X, stroke[index].Y) * scale);
                painter.Stroke();
            }
        }
    }
}
