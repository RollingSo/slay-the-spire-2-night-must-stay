#nullable enable
using System;
using Godot;

namespace NightMustStay.Core.Nodes.Vfx;

/// <summary>Wind drawn behind the Guardian while the native attack animation starts.</summary>
public partial class GuardianHeavenfallPreludeVfx : CombatVfxCanvas
{
    private static readonly Color Deep = new("062644"), Edge = new("31CCF1");
    public const float RiseTime = .15f;
    private float _age;

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age >= .28f) QueueFree();
        else QueueRedraw();
    }

    public override void _Draw()
    {
        float rise = Ease(0, RiseTime, _age);
        float alpha = Ease(0, .027f, _age) * (1 - Ease(.15f, .28f, _age));
        var ink = Fade(Deep, alpha * .78f);
        var edge = Fade(Edge, alpha * .8f);
        for (int side = -1; side <= 1; side += 2)
        {
            var root = new Vector2(side * 24, 16 - rise * 25);
            var tip = new Vector2(side * (154 - rise * 39), -45 - rise * 115);
            Poly(ink, root, tip, tip + new Vector2(side * 6, 58), root + new Vector2(side * 26, 46));
            DrawLine(root, tip, edge, 3, true);
            for (int feather = 0; feather < 3; feather++)
            {
                Vector2 p = root.Lerp(tip, .35f + feather * .24f) + Vector2.Down * (43 + feather * 8);
                Vector2 plume = p + new Vector2(side * (54 - feather * 6), -72 - 32 * rise);
                Poly(ink, root, plume, p);
                Poly(edge, p, plume, p + new Vector2(-side * 10, 1));
            }
        }
    }
}

/// <summary>A folded-wing dive at the hit anchor, then a wind ring at the target's feet.</summary>
public partial class GuardianHeavenfallImpactVfx : CombatVfxCanvas
{
    public const float Duration = .72f;
    public Vector2 GroundOffset { get; init; }
    public float Facing { get; init; } = 1f;
    public Action? OnStart { get; init; }

    private readonly Vector2[] _ring = new Vector2[41];
    private float _age;

    public override void _Ready() => OnStart?.Invoke();

    public override void _Process(double delta)
    {
        _age += (float)delta;
        if (_age >= Duration) QueueFree();
        else QueueRedraw();
    }


    private static readonly Color Abyss = new("03132F"), Sky = new("0088C4"), Ice = new("55E6FF"),
        Gold = new("FFB42A"), Core = new("FFFADE"), Rock = new("352131");
    private static readonly Vector2[] Orbit = MakeOrbit();

    private static Vector2[] MakeOrbit()
    {
        var points = new Vector2[41];
        for (int i = 0; i < points.Length; i++)
            points[i] = Vector2.FromAngle(i * Mathf.Tau / (points.Length - 1));
        return points;
    }

    public override void _Draw()
    {
        float t = _age;
        float drive = Ease(0, .075f, t);
        float dive = 1 - Ease(.065f, .30f, t);
        Vector2 foot = GroundOffset;
        if (dive > 0)
        {
            Vector2 tip = foot * drive;
            Vector2 crown = new(-Facing * 39, -324 + drive * 58 + (1 - dive) * 127);
            Vector2 axis = crown - tip;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 wing = Vector2.Right * side * (side == Facing ? 113 : 151);
                for (int i = 0; i < 4; i++)
                {
                    float length = i switch { 0 => .78f, 1 => .95f, 2 => .58f, _ => .73f };
                    Vector2 tail = tip + axis * (length + side * .045f) + wing * (.22f + i * .29f);
                    Vector2 basePoint = tip + axis * (.032f * i) + wing * (.042f * i);
                    Vector2 mid = basePoint.Lerp(tail, .64f);
                    Poly(Fade(Abyss, dive), basePoint, mid + wing * .16f, tail, mid - wing * .14f);
                    Poly(Fade(Sky, dive), basePoint, tail, mid - wing * .106f);
                    Poly(Fade(Ice, dive), basePoint, mid - wing * .08f, tail.Lerp(mid, .53f) - wing * .021f);
                }
            }
            Poly(Fade(Ice, dive), tip, tip + axis * .66f + Vector2.Left * 24, crown, tip + axis * .49f + Vector2.Right * 19);
            Poly(Fade(Core, dive), tip, tip + axis * .75f + Vector2.Left * 10, crown, tip + axis * .34f + Vector2.Right * 6);
            Shard(Vector2.Zero, 97, 8, -.09f * Facing, Fade(Core, 1 - Ease(.023f, .12f, t)));
        }
        if (t <= .025f) return;
        float flight = Mathf.Clamp((t - .025f) / .62f, 0, 1);
        float wave = 1 - Mathf.Pow(1 - flight, 4);
        float a = Ease(.025f, .078f, t) * (1 - Ease(.23f, Duration, t));
        float radius = 19 + 222 * wave;
        for (int i = 0; i < _ring.Length; i++)
        {
            Vector2 p = Orbit[i] * radius;
            _ring[i] = foot + new Vector2(p.X, p.Y * .16f - p.X * .085f * Facing);
        }
        DrawPolyline(_ring, Fade(Gold, a * .36f), 31 - 23 * wave, true);
        DrawPolyline(_ring, Fade(Core, a), 10 - 8 * wave, true);
        float blast = a * (1 - Ease(.123f, .39f, t));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 6; i++)
            {
                float x = side * (57 + i * 33);
                float h = 39 + (i * 43 + side * 17) % 102;
                Vector2 ray = new(x, -h);
                if (blast > .001f)
                {
                    Vector2 end = foot + ray * (.55f + wave);
                    Poly(Fade(Gold, blast), foot, end, foot + ray * .44f + Vector2.Down * 26);
                    Poly(Fade(Core, blast), foot, end, foot + ray * .31f + Vector2.Down * 7);
                }
                Vector2 chip = foot + new Vector2(x * wave, -4 * h * flight * (1 - flight));
                float angle = side * (i + flight * 4);
                Shard(chip, 11 + i * 2, 5 + i, angle, Fade(Gold, a));
                Shard(chip + Vector2.Down * 2, 9 + i * 2, 4 + i, angle, Fade(Rock, a));
            }
        }
        Shard(foot, radius, 18 * blast, -.085f * Facing, Fade(Core, blast));
        Shard(foot, 78, 10 * blast, 1.52f, Fade(Core, blast));
    }
}
