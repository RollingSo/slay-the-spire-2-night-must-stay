#nullable enable
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace NightMustStay.Core.Nodes.Vfx;

public partial class WylderEndTheNightVfx : CombatVfxCanvas
{
    private enum Phase { Prelude, Impact }
    private Phase _phase;
    private float _age;
    private Vector2 _focus;

    public static async Task PlayPrelude(Creature owner)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive
            || NCombatRoom.Instance?.CombatVfxContainer is not { } container
            || owner?.GetCreatureNode() is not { } node) return;

        container.AddChildSafely(new WylderEndTheNightVfx
        {
            _phase = Phase.Prelude, _focus = CombatVfxAnchor.Local(container, node.VfxSpawnPosition), ZIndex = 28,
        });
        await Cmd.Wait(NGrandFinaleVfx.totalAnticipationDuration, false);
        if (GodotObject.IsInstanceValid(container) && container.IsInsideTree())
            MegaCrit.Sts2.Core.Nodes.NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short, -1f);
    }

    public static Node2D? CreateImpact(Creature target)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive || target == null || target.IsDead
            || target.GetCreatureNode() is not { } node) return null;
        var root = new WylderEndTheNightVfx
        {
            _phase = Phase.Impact, _focus = CombatVfxAnchor.Local(target.GetVfxContainer(), node.VfxSpawnPosition), ZIndex = 29,
        };

        return root;
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        float lifetime = _phase == Phase.Prelude ? NGrandFinaleVfx.totalAnticipationDuration + .08f : .76f;
        if (_age >= lifetime) { QueueFree(); return; }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_phase == Phase.Prelude) DrawPrelude(); else DrawImpact();
    }


    private const float Angle = -.635f;
    private static readonly Vector2 Axis = Vector2.FromAngle(Angle);
    private static readonly Vector2 Normal = Axis.Orthogonal();
    private static readonly Color Ink = new("11091D"), Plum = new("502057"), Lilac = new("CA9ACB"), Ivory = new("FFF9E5");

    private void DrawPrelude()
    {
        float t = _age / NGrandFinaleVfx.totalAnticipationDuration;
        float gather = Ease(0, .86f, t);
        float snap = Ease(.87f, 1, t);
        float a = Ease(0, .22f, t) * (1 - Ease(.96f, 1.045f, t));
        // Draw the curtains in blade space. The negative space contracts to a hairline.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 n = Normal * side;
            for (int i = 0; i < 5; i++)
            {
                float u = Ease(i * .066f, .94f, t);
                float tooth = 25 + (i * 47 + side * 22) % 67;
                Vector2 p = _focus + Axis * (i * 57 - 120 - 50 * u) + n * (188 - 181 * u + snap * 54 + tooth * (1 - u));
                Poly(Fade(Ink, a * .82f), p, p + Axis * (58 + tooth) + n * 22,
                    p + Axis * (80 + tooth) + n * (44 + tooth), p - Axis * (42 + tooth) + n * (51 + tooth));
                Poly(Fade(Plum, a), p, p + Axis * 64 + n * 42, p + Axis * 16 + n * 23);
                Shard(p + n * 6, 14 + 22 * u, 1.6f, Angle, Fade(Lilac, a * u));
            }
        }
        Vector2 focus = _focus + Axis * (snap * 180);
        Shard(focus, 115 * gather + snap * 205, 2 + snap * 17, Angle, Fade(Ivory, a));
        Shard(focus, 8 + 62 * gather, 4, Angle + Mathf.Pi / 2, Fade(Ivory, a * gather));
    }

    private void DrawImpact()
    {
        float t = _age;
        float burst = 1 - Mathf.Pow(1 - Mathf.Min(t / .36f, 1), 3);
        float shut = Ease(.10f, .48f, t);
        float a = 1 - Ease(.16f, .59f, t);
        float width = (38 + 33 * Ease(0, .064f, t)) * (1 - shut);
        float reach = 244 + 111 * burst;
        Vector2 tip = _focus + Axis * reach;
        Vector2 heel = _focus - Axis * (reach * .85f - 155 * shut);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 n = Normal * side;
            Vector2 lip = _focus - Axis * 95 + n * width;
            Poly(Fade(Ink, a), heel, lip + n * 69, tip, _focus);
            for (int i = 0; i < 7; i++)
            {
                float f = (i + .42f + side * .26f) / 7;
                float jag = 15 + (i * 37 + 21 + side * 17) % 53;
                Vector2 p = heel.Lerp(tip, f) + n * (width * (1 - f) + burst * jag);
                Poly(Fade(Ink, a), p - Axis * jag, p + n * jag * .72f - Axis * 58, p + Axis * (jag + 51));
                Poly(Fade(Plum, a), p - Axis * 6, p + n * jag * .52f - Axis * 43, p + Axis * (jag + 22) + n * 4);
                Shard(p + n * (jag + burst * 47), (13 + jag * .42f) * (1 - shut * .8f),
                    2 + i % 4, Angle + side * .15f, Fade(i % 3 == 0 ? Ivory : Plum, 1 - Ease(.19f, .76f, t)));
                if (width > 1)
                    Poly(Fade(Ivory, a), p - n * burst * jag, p - n * burst * jag + n * width * (.16f + jag * .004f) - Axis * jag * .22f,
                        p - n * burst * jag + Axis * (jag + 21));
            }
            Poly(Fade(Ivory, a), heel, lip, tip);
        }
        Poly(Fade(Lilac, a * .54f), heel, _focus + Normal * (width * .13f), tip);
        Shard(_focus, 143, 9, Angle + 1.57f, Fade(Ivory, 1 - Ease(.02f, .12f, t)));
    }
}
