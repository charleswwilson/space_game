using System;
using Godot;
using SpaceGame.Sim;

namespace SpaceGame;

/// <summary>Strategy camera: edge or arrow keys to pan, middle-drag to rotate, wheel to zoom.</summary>
public partial class CameraRig : Camera3D
{
    public const float Near_ = 130;
    private float _farthest = 4600, _reach = Battle.SpaceRadius;
    private Vector3 _centre;
    public Vector3 Focus;
    public float Distance = 1000, Yaw, Pitch = Mathf.DegToRad(50);
    public bool EdgePan = true, Locked = true;
    private float _wantDistance = 1000;
    private Vector3 _wantFocus;

    public override void _Ready() { Fov = 45; Near = 5; Far = 14000; Current = true; }

    /// <summary>How far the view may pan from the centre, and zoom out.</summary>
    public void SetLimits(Vector3 centre, float reach, float farthest, float sight) { _centre = centre; _reach = reach; _farthest = farthest; Far = sight; }

    public void JumpTo(Vector3 focus, float distance, bool instant = false)
    {
        _wantFocus = focus; _wantDistance = distance;
        if (instant) { Focus = focus; Distance = distance; Aim(); }
    }

    public Vector3 Ground(Vector2 screen)
    {
        var o = ProjectRayOrigin(screen);
        var d = ProjectRayNormal(screen);
        if (d.Y > -.02f) d.Y = -.02f;
        return o + d * (-o.Y / d.Y);
    }

    public void Zoom(float steps, Vector2 mouse)
    {
        float old = _wantDistance;
        _wantDistance = Mathf.Clamp(_wantDistance * MathF.Pow(1.18f, steps), Near_, _farthest);
        // Zooming in heads for the mouse; zooming out pulls straight back.
        if (steps < 0) _wantFocus += (Ground(mouse) - Focus).LimitLength(Distance) * (1 - _wantDistance / old);
        KeepOnMap();
    }

    public void Turn(Vector2 drag)
    {
        Yaw -= drag.X * .005f;
        Pitch = Mathf.Clamp(Pitch + drag.Y * .004f, Mathf.DegToRad(18), Mathf.DegToRad(88));
    }

    private void KeepOnMap() => _wantFocus = _centre + (new Vector3(_wantFocus.X, 0, _wantFocus.Z) - _centre).LimitLength(_reach);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!Locked)
        {
            var move = Vector2.Zero;
            if (Input.IsKeyPressed(Key.Left)) move.X--;
            if (Input.IsKeyPressed(Key.Right)) move.X++;
            if (Input.IsKeyPressed(Key.Up)) move.Y--;
            if (Input.IsKeyPressed(Key.Down)) move.Y++;
            var view = GetViewport().GetVisibleRect();
            var m = GetViewport().GetMousePosition();
            if (EdgePan && GetWindow().HasFocus() && view.Grow(2).HasPoint(m) && !Input.IsMouseButtonPressed(MouseButton.Middle))
            {
                if (m.X < 5) move.X--;
                if (m.X > view.Size.X - 6) move.X++;
                if (m.Y < 5) move.Y--;
                if (m.Y > view.Size.Y - 6) move.Y++;
            }
            if (move != Vector2.Zero)
            {
                _wantFocus += new Vector3(move.X, 0, move.Y).Normalized().Rotated(Vector3.Up, Yaw) * _wantDistance * .9f * dt;
                KeepOnMap();
            }
        }
        float k = 1 - MathF.Exp(-dt * 11);
        Focus = Focus.Lerp(_wantFocus, k);
        Distance = Mathf.Lerp(Distance, _wantDistance, k);
        Aim();
    }

    private void Aim()
    {
        var back = new Vector3(0, MathF.Sin(Pitch), MathF.Cos(Pitch)).Rotated(Vector3.Up, Yaw);
        Position = Focus + back * Distance;
        LookAt(Focus, Pitch > 1.5f ? new Vector3(0, 0, -1).Rotated(Vector3.Up, Yaw) : Vector3.Up);
    }
}
