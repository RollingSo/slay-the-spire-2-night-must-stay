#nullable enable
using Godot;

namespace NightMustStay.Core.Nodes.Vfx;

internal static class CombatVfxAnchor
{
    // Factories return an unparented node. Convert from the creature marker's
    // global coordinates to the actual parent before the engine adds the node.
    internal static Vector2 Local(CanvasItem? parent, Vector2 global) =>
        parent?.GetGlobalTransform().AffineInverse() * global ?? global;
}
