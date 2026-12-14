using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace NightMustStay.Core.Nodes.Vfx;

public partial class DuchessMidnightWaltzVfx : CombatVfxCanvas
{
    private enum Phase { Prelude, Impact }

    private Phase _phase;
    private float _age;
    private Vector2 _focus;
    private bool _manual;
    private Vector2 _ground = new(0, 85);
    // Deterministic offline checks do not instantiate any native production VFX.
    internal void Seek(float progress, bool impact, Vector2 focus)
    {
        _manual = true;
        _phase = impact ? Phase.Impact : Phase.Prelude;
        _focus = focus;
        _ground = focus + new Vector2(0, 85);
        _age = Mathf.Clamp(progress, 0f, 1f) * (impact ? 0.7f : FinaleAnticipationDuration);
        QueueRedraw();
    }

    public static async Task PlayPrelude(Creature owner)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive
            || NCombatRoom.Instance?.CombatVfxContainer is not { } container
            || owner?.GetCreatureNode() is not { } ownerNode)
            return;

        container.AddChildSafely(new DuchessMidnightWaltzVfx
        {
            Name = "DuchessMidnightWaltzPrelude",
            _phase = Phase.Prelude,
            _focus = CombatVfxAnchor.Local(container, ownerNode.VfxSpawnPosition),
            _ground = CombatVfxAnchor.Local(container, ownerNode.GetBottomOfHitbox()),
            ZIndex = 26,
        });

        await Cmd.Wait(FinaleAnticipationDuration, false);
        if (GodotObject.IsInstanceValid(container) && container.IsInsideTree())
            MegaCrit.Sts2.Core.Nodes.NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, -1f);
    }

    public static Node2D CreateImpact(Creature target)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive || target == null || target.IsDead)
            return null;

        if (target.GetCreatureNode() is not { } targetNode) return null;

        return new DuchessMidnightWaltzVfx
        {
            Name = "DuchessMidnightWaltzImpact",
            _phase = Phase.Impact,
            _focus = CombatVfxAnchor.Local(target.GetVfxContainer(), targetNode.VfxSpawnPosition),
            ZIndex = 27,
        };
    }

    public override void _Process(double delta)
    {
        if (_manual) return;
        _age += (float)delta;
        float lifetime = _phase == Phase.Prelude
            ? FinaleAnticipationDuration + 0.12f
            : 0.7f;
        if (_age >= lifetime)
        {
            QueueFree();
            return;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (DuchessRegalia.Available)
        {
            bool impact = _phase == Phase.Impact;
            DuchessRegalia.Waltz(this, _focus, _ground,
                _age / (impact ? .7f : FinaleAnticipationDuration), impact);
            return;
        }
        if (_phase == Phase.Prelude)
            DrawPrelude();
        else
            DrawImpact();
    }

    private static readonly Color Gold = new("FFBD54"), Light = new("FFF3B4"), Sea = new("129ABB"),
        Foam = new("ACFFF6"), Violet = new("24153F");
    private static readonly Vector2[] Dial = MakeDial();
    private readonly Vector2[] _arc = new Vector2[14];
    private Vector2[] _clock;
    private readonly Vector2[] _blade = new Vector2[26];
    private readonly Vector2[] _ticks = new Vector2[24];

    private static Vector2[] MakeDial()
    {
        var dial = new Vector2[12];
        for (int i = 0; i < dial.Length; i++) dial[i] = Vector2.FromAngle(i * Mathf.Tau / 12);
        return dial;
    }

    // One polyline per sweep. Reuse it after Godot copies the submitted points.
    private void Sweep(Vector2 center, Vector2 size, float tilt, float start, float span, float width, Color color)
    {
        if (color.A < .005f || width < .2f) return;
        var x = Vector2.FromAngle(tilt);
        var y = new Vector2(-x.Y, x.X);
        // Short arcs span at most a third-turn. Only the caster draws the full dial.
        var points = span > Mathf.Pi ? (_clock ??= new Vector2[45]) : _arc;
        var d = Vector2.FromAngle(start);
        var step = Vector2.FromAngle(span / (points.Length - 1));
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = center + x * (size.X * d.X) + y * (size.Y * d.Y);
            d = new(d.X * step.X - d.Y * step.Y, d.X * step.Y + d.Y * step.X);
        }
        DrawPolyline(points, color, width, true);
    }

    private void DrawPrelude()
    {
        float t = _age / FinaleAnticipationDuration;
        float a = Ease(0, .18f, t) * (1 - Ease(.94f, 1.07f, t));
        float close = Ease(.78f, 1, t);
        float r = 127 + 45 * (1 - Ease(0, .74f, t)) - 28 * close;
        Vector2 c = _focus + Vector2.Up * 18;
        Sweep(c, Vector2.One * r, 0, 0, Mathf.Tau, 13, Fade(Violet, .72f * a));
        Sweep(c, Vector2.One * r, 0, 0, Mathf.Tau, 2, Fade(Gold, a));
        for (int i = 0; i < Dial.Length; i++)
        {
            _ticks[2 * i] = c + Dial[i] * (r - (i % 3 == 0 ? 22 : 12));
            _ticks[2 * i + 1] = c + Dial[i] * (r + 3);
        }
        DrawMultiline(_ticks, Fade(Gold, a), 4, true);
        float hand = -Mathf.Pi / 2 - 2.1f * (1 - Ease(.06f, .94f, t));
        Shard(c + Vector2.FromAngle(hand) * r * .41f, r * .54f, 4, hand, Fade(Light, a));
        Vector2 noon = c + Vector2.Up * (r + 16);
        var numeral = Fade(Light, a);
        DrawLine(noon + new Vector2(-17,-11), noon + new Vector2(-5,11), numeral, 3, true);
        DrawLine(noon + new Vector2(-5,-11), noon + new Vector2(-17,11), numeral, 3, true);
        DrawLine(noon + new Vector2(3,-11), noon + new Vector2(3,11), numeral, 3, true);
        DrawLine(noon + new Vector2(12,-11), noon + new Vector2(12,11), numeral, 3, true);

        Vector2 size = new(155 + close * 64, 38);
        float turn = t * Mathf.Tau + close * 1.8f;
        for (int i = 0; i < 3; i++)
        {
            float angle = i * Mathf.Tau / 3 + .51f;
            Sweep(_ground, size, 0, turn + angle, 1.81f, 8, Fade(Sea, a));
            Sweep(_ground, size * .88f, 0, turn + angle + .33f, 1.46f, 2, Fade(Foam, a));
            float beat = Ease(.08f + i * .27f, .19f + i * .27f, t);
            if (beat <= 0) continue;
            Vector2 step = _ground + Vector2.FromAngle(angle) * size * .8f;
            Vector2 toe = Vector2.FromAngle(angle + 1.17f);
            Shard(step, 23, 10, toe.Angle(), Fade(Gold, beat * a * .63f));
            Shard(step + toe * 6, 12, 6, toe.Angle(), Fade(Light, beat * a));
            DrawCircle(step - toe * 10, 4, Fade(Light, beat * a));
        }
    }

    private void Blade(Vector2 size, float tilt, float head, float alpha)
    {
        if (alpha < .01f) return;
        Vector2 x = Vector2.FromAngle(tilt);
        Vector2 y = new(-x.Y, x.X);
        for (int i = 0; i <= 13; i++)
        {
            float u = i / 13f;
            var d = Vector2.FromAngle(head - 2.04f * (1 - u));
            var offset = x * (size.X * d.X) + y * (size.Y * d.Y);
            _arc[i] = _blade[i] = _focus + offset;
            if (i > 0 && i < 13)
                _blade[26 - i] = _focus + offset * (1 - .32f * u * (1 - u) * (1 + 5 * u) * alpha);
        }
        DrawColoredPolygon(_blade, Fade(Sea, alpha));
        DrawPolyline(_arc, Fade(Foam, alpha), 3.5f * alpha, true);
    }

    private void DrawImpact()
    {
        float t = _age;
        float spin = 1 - Mathf.Pow(1 - Mathf.Min(t / .56f, 1), 3);
        float a = 1 - Ease(.12f, .63f, t);
        float tilt = -.53f + spin * .77f;
        float radius = 101 + spin * 50;
        Vector2 size = new(radius, radius * .48f);
        // Three linked blades, one contact. Only the caster owns the clock.
        for (int i = 0; i < 3; i++)
        {
            float head = spin * 3.7f + i * Mathf.Tau / 3;
            Vector2 p = _focus + (Vector2.FromAngle(head) * size).Rotated(tilt);
            Sweep(_focus, size * .89f, tilt, head - 1.91f, 1.81f, 14 * a, Fade(Violet, .86f * a));
            Blade(size, tilt, head, a);
            Sweep(_focus, size * 1.16f, tilt, head - 1.22f, 1.12f, 2 * a, Fade(Gold, a));
            Shard(p, 19, 5, tilt + 1.57f, Fade(Gold, a));
            Shard(p, 11, 3, tilt, Fade(Light, a));
        }
        float cut = 1 - Ease(.044f, .27f, t);
        Shard(_focus, 154, 17 * cut, -.57f, Fade(Gold, cut));
        Shard(_focus, 186, 7 * cut, -.57f, Fade(Light, cut));
        Shard(_focus, 83, 7 * cut, 1.33f, Fade(Light, cut));
        for (int i = 0; i < 6; i++)
        {
            var p = _focus + Dial[i * 2] * (52 + spin * (61 + i % 2 * 34)) + Vector2.Down * (t * t * 106);
            Shard(p, 11 - 9 * t, 3, t * 5 + i, Fade(i % 2 == 0 ? Gold : Foam, 1 - Ease(.21f, .7f, t)));
        }
    }
}
