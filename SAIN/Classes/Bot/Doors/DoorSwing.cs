using System;
using System.Numerics;

namespace SAIN.SAINComponent.Classes.Mover;

// The quarter circle a hinged leaf sweeps between shut and open
internal readonly struct DoorSwing
{
    private const float BodyRadius = .4f;
    private const float SideMargin = .25f;
    private const float FloorHeight = 1.6f;
    private const float StepOutExtra = .3f;

    private readonly Vector3 _hinge;
    private readonly Vector3 _shut;
    private readonly Vector3 _open;
    private readonly float _reach;

    private DoorSwing(Vector3 hinge, Vector3 shut, Vector3 open, float reach)
    {
        _hinge = hinge;
        _shut = shut;
        _open = open;
        _reach = reach;
    }

    internal static bool TryCreate(Vector3 hinge, Vector3 shutLeaf, Vector3 openLeaf, out DoorSwing swing)
    {
        swing = default;
        shutLeaf.Y = 0f;
        openLeaf.Y = 0f;
        float length = Math.Max(shutLeaf.Length(), openLeaf.Length());
        if (
            !float.IsFinite(hinge.LengthSquared())
            || !float.IsFinite(length)
            || shutLeaf.LengthSquared() < .01f
            || openLeaf.LengthSquared() < .01f
        )
        {
            return false;
        }

        swing = new DoorSwing(hinge, Vector3.Normalize(shutLeaf), Vector3.Normalize(openLeaf), length + BodyRadius);
        return true;
    }

    internal bool Contains(Vector3 position)
    {
        var offset = position - _hinge;
        if (Math.Abs(offset.Y) > FloorHeight)
        {
            return false;
        }

        offset.Y = 0f;
        return offset.LengthSquared() < _reach * _reach
            && Vector3.Dot(offset, _shut) > -SideMargin
            && Vector3.Dot(offset, _open) > -SideMargin;
    }

    internal Vector3 StepOut(Vector3 position)
    {
        var outward = position - _hinge;
        outward.Y = 0f;
        if (outward.LengthSquared() < .01f)
        {
            outward = _shut + _open;
        }

        var target = _hinge + Vector3.Normalize(outward) * (_reach + StepOutExtra);
        target.Y = position.Y;
        return target;
    }

    // A straight line to a corner behind the open leaf crosses the leaf. The body first has to pass the free end on its own side.
    internal bool TryPassEnd(Vector3 position, Vector3 corner, out Vector3 near, out Vector3 far)
    {
        near = default;
        far = default;
        var side = new Vector3(-_open.Z, 0f, _open.X);
        float ownSide = Vector3.Dot(position - _hinge, side);
        if (ownSide * Vector3.Dot(corner - _hinge, side) >= 0f)
        {
            return false;
        }

        var end = _hinge + _open * (_reach + StepOutExtra);
        end.Y = position.Y;
        var offset = side * (Math.Sign(ownSide) * BodyRadius);
        near = end + offset;
        far = end - offset;
        return true;
    }
}
